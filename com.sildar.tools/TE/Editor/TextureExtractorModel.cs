#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEngine;

namespace Sildar.TextureExtractor
{
    // Data classes of the Texture Extractor (entries, scan state, transfer result).
    internal enum TransferMode { Copy, Move }

    // What the Output folder moves or copies.
    internal enum TransferParts { Both, MaterialsOnly, TexturesOnly }

    // One texture slot of one material.
    internal class TextureEntry
    {
        public string PropertyName;
        public Texture Texture;
        public bool Selected;
    }

    // One material and its detected textures.
    internal class MaterialEntry
    {
        public Material Material;
        public string MaterialPath;   // Example: Assets/Materials/Hero.mat
        public string TargetFolder;   // Example: Assets/Materials/Hero
        public string Error;          // Not empty = material cannot be processed
        public bool Foldout = true;
        public int SkippedCount;
        public int UnusedSlots;       // Cleaner-unused slots the copy would keep; counted once per scan (card note, audit E7)
        public bool IgnoredFoldout = false; // Closed by default, so the main list keeps the space.
        public readonly List<TextureEntry> Ignored = new List<TextureEntry>();
        public readonly List<TextureEntry> Textures = new List<TextureEntry>();
        public readonly List<Renderer> Renderers = new List<Renderer>(); // Renderers of an added avatar that use it (Sync groups); empty = added as a material / folder
    }

    // A problem slot found by the Cleaner or Missing References scans.
    internal class SlotInfo
    {
        public string Property;
        public string Description;
    }

    // Result of one scan in an issue tab.
    internal class IssueState
    {
        public bool Scanned;
        public string Note;
        public readonly Dictionary<Material, List<SlotInfo>> Data = new Dictionary<Material, List<SlotInfo>>();
        public int Total()
        {
            int n = 0;
            foreach (var pair in Data) n += pair.Value.Count;
            return n;
        }
    }

    // One texture slot that points to a file of a duplicate group.
    internal class DuplicateSlot
    {
        public Material Material;
        public string Property;
        public string Path;   // Example: Assets/Textures/Hero_d.png
    }

    // Texture files with identical bytes but different names / GUIDs.
    internal class DuplicateGroup
    {
        public readonly List<string> Files = new List<string>();      // Asset paths, sorted
        public readonly List<DuplicateSlot> Slots = new List<DuplicateSlot>();
        public string Keeper;                                          // The file the others can be pointed to
        public bool ImportMismatch;                                    // True = same bytes, different import settings: not mergeable
        public int SlotCount(string path)
        {
            int n = 0;
            foreach (DuplicateSlot s in Slots) if (s.Path == path) n++;
            return n;
        }
    }

    // Result of the identical-textures scan.
    internal class DuplicateScanResult
    {
        public readonly List<DuplicateGroup> Groups = new List<DuplicateGroup>();       // Mergeable
        public readonly List<DuplicateGroup> Mismatches = new List<DuplicateGroup>();   // Same file, different import settings
        public int LockedMaterials;   // Locked Poiyomi materials in the list: counted so the UI can say its hidden slots are included
    }

    // Result of one "Merge" of identical textures.
    internal class MergeResult
    {
        public int SlotsChanged;
        public int MaterialsChanged;
        public int SkippedMaterials;   // Read-only materials
        public readonly List<string> NoLongerUsed = new List<string>();   // Files no slot of the list uses now (never deleted by the tool)
        public string Report;
    }

    // Result of one Copy / Move run.
    internal class TransferResult
    {
        public int Success;
        public int Skipped;
        public int Failed;
        public string Report;
    }
}
#endif

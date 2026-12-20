#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEngine;

namespace Sildar.TextureExtractor
{
    // The shader families the Sync tab can read (Poiyomi, lilToon) and the one place that picks the reader for a material.
    // A target is ready only when it has the SOURCE's family; every other shader is "Other". Every lilToon Multi variant
    // (Multi, Multi Fur, Multi Gem...) is one family: a normal lilToon is not a target of a Multi source, nor the reverse.
    internal enum SyncFamily { Other, Poiyomi, LilToon, LilToonMulti }

    internal static class SyncShaders
    {
        internal static SyncFamily FamilyOf(Material material)
        {
            if (material == null || material.shader == null) return SyncFamily.Other;
            if (PoiVersion.IsPoiyomi(material)) return SyncFamily.Poiyomi;
            if (LilToonSyncSections.IsLilToon(material))
                return LilToonSyncSections.IsMulti(material) ? SyncFamily.LilToonMulti : SyncFamily.LilToon;
            return SyncFamily.Other;
        }

        // The sections of the material's shader (a locked Poiyomi material is the caller's check).
        internal static List<SyncSection> ReadWanted(Material material)
        {
            switch (FamilyOf(material))
            {
                case SyncFamily.Poiyomi: return MaterialSyncSections.ReadWanted(material.shader);
                case SyncFamily.LilToon:
                case SyncFamily.LilToonMulti: return LilToonSyncSections.ReadWanted(material.shader);
                default: return new List<SyncSection>();
            }
        }

        // True when Sync can copy from source to target: both read by the same reader.
        internal static bool SameFamily(Material source, Material target)
        {
            SyncFamily family = FamilyOf(source);
            return family != SyncFamily.Other && family == FamilyOf(target);
        }
    }
}
#endif

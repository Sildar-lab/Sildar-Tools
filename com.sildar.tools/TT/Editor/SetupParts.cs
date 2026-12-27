using System;
using System.Collections.Generic;
using UnityEngine;

namespace Sildar.ToggleTweak.Editor
{
    // The data file another tool keeps for an avatar. Toggle Tweak can not reference Component Tweak, so the tool registers
    // its part here when Unity loads, and "Duplicate avatar" copies that data too.
    internal abstract class SetupPart
    {
        // The tool's name as the user knows it.
        public abstract string Name { get; }
        public abstract Type DataType { get; }

        // The avatar's data file (the first one), or null.
        public abstract ScriptableObject Find(GameObject avatar);

        // Where Create puts the file, for the question before it.
        public abstract string PlaceFor(GameObject avatar);

        // Makes an empty data file for the avatar in the tool's own folder.
        public abstract ScriptableObject Create(GameObject avatar);

        // Copies the data of `original` for `copy` (an avatar in the scene with its new name). Null when the original has none.
        // Throws when the file can not be copied.
        public abstract ScriptableObject CopyData(GameObject original, GameObject copy);
    }

    // The registered parts, one per data type.
    internal static class SetupParts
    {
        private static readonly List<SetupPart> parts = new List<SetupPart>();

        public static IList<SetupPart> All { get { return parts.AsReadOnly(); } }

        public static void Register(SetupPart part)
        {
            parts.RemoveAll(p => p.DataType == part.DataType);
            parts.Add(part);
        }

        public static void Unregister(SetupPart part)
        {
            parts.Remove(part);
        }
    }
}

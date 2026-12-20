using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Sildar.ToggleTweak.Editor;
using UnityEngine;

namespace Sildar.ComponentTweak.Editor
{
    // Avatar tab: automatic sub-groups inside a big group (a creator avatar's 63 hair chains -> HairLong, Hair_Main_Back, ...).
    // Key = the chain root's parent bone when it is the creator's own bone (not humanoid, not the avatar or armature root),
    // else the name stem (the name without its index and side). Only in groups of MinGroup+ chains; a sub-group needs
    // MinSub+ chains and is never the whole group. Nothing is saved: names and members come from the bones every time.
    internal static class SubGroups
    {
        internal const int MinGroup = 8;
        internal const int MinSub = 3;

        internal sealed class SubGroup
        {
            public string key, name;
            public List<PhysBoneInfo> members = new List<PhysBoneInfo>();
            public long cost;
        }

        // The sub-groups of one group (rows = every chain of the group, not only the shown ones), most costly first.
        internal static List<SubGroup> Build(List<PhysBoneInfo> rows, HashSet<Transform> humanoidBones, Transform avatarRoot)
        {
            var result = new List<SubGroup>();
            if (rows == null || rows.Count < MinGroup)
                return result;

            var byKey = new Dictionary<string, SubGroup>();
            var order = new List<SubGroup>();
            foreach (PhysBoneInfo pb in rows)
            {
                Transform root = pb.chainRoot != null ? pb.chainRoot : pb.component != null ? pb.component.transform : null;
                string key, name;
                Transform parent = root != null ? root.parent : null;
                if (parent != null && parent != avatarRoot && parent.parent != avatarRoot
                    && (humanoidBones == null || !humanoidBones.Contains(parent)))
                {
                    key = "p " + AvatarDescriptorUtility.PathOf(parent, avatarRoot);
                    name = Regex.Replace(parent.name, "^root[_ .-]?", "", RegexOptions.IgnoreCase);
                    if (name.Length == 0)
                        name = parent.name;
                }
                else
                {
                    name = Stem(pb.DisplayName);
                    key = "s " + name.ToLowerInvariant();
                }
                SubGroup sub;
                if (!byKey.TryGetValue(key, out sub))
                {
                    sub = new SubGroup { key = key, name = name };
                    byKey[key] = sub;
                    order.Add(sub);
                }
                sub.members.Add(pb);
                sub.cost += pb.Cost;
            }

            foreach (SubGroup sub in order)
                if (sub.members.Count >= MinSub && sub.members.Count < rows.Count)
                    result.Add(sub);
            // Stable: by cost, then size, then name.
            return result.OrderByDescending(s => s.cost).ThenByDescending(s => s.members.Count)
                .ThenBy(s => s.name, StringComparer.OrdinalIgnoreCase).ToList();
        }

        private static readonly Regex SideEnd = new Regex(@"([._ -](l|r|left|right)|(?-i:(?<=[a-z])(Left|Right)))$", RegexOptions.IgnoreCase);
        private static readonly Regex IndexEnd = new Regex(@"[._ -]?\d+$");
        // One capital after a lower-case letter or a separator: HairLongA, Hair_A (not the end of a real word like "BUN").
        private static readonly Regex LetterEnd = new Regex(@"(?<=[a-z._ -])[A-Z]$");

        // The name without its side, index and one series letter: Hair_LongA -> Hair_Long, Head_accessoriesB_L ->
        // Head_accessories, Hair_Main_SideB1 -> Hair_Main_Side, Skirt.002 -> Skirt.
        internal static string Stem(string name)
        {
            string s = (name ?? "").Trim();
            string before = s;
            s = SideEnd.Replace(s, "");
            s = IndexEnd.Replace(s, "");
            // "Hair_LongL" is a letter series, not a side: SideEnd needs a separator before a bare L / R.
            s = LetterEnd.Replace(s, "");
            s = IndexEnd.Replace(s, "");
            s = s.TrimEnd('_', '.', ' ', '-');
            return s.Length > 0 ? s : before;
        }
    }
}

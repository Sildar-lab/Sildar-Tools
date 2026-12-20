using System;
using System.Collections.Generic;
using UnityEngine;

namespace Sildar.ComponentTweak.Editor
{
    // Avatar tab: left / right twins that show as one row (Sleeve_L + Sleeve_R -> "Sleeve_L/R").
    // 1. The twin is the mirrored name (ColliderHelper.MirrorName); with duplicate names the k-th pairs with the k-th, only
    //    when both sides have the same count.
    // 2. Else names that differ in one char, L vs R (BLCKCATL1_2, SideL / SideR), only when it is not a letter series
    //    (Hair_LongL / Hair_LongR sit in Hair_LongA..Y) and the two roots are on opposite sides.
    // 3. Left / right comes from the position (avatar-local x, the avatar's left is -x), not from the name.
    // Pure: names and positions in, index pairs out. Nothing is saved.
    internal static class SidePairs
    {
        // Closer to the middle than this (avatar-local units) is no side.
        private const float MiddleEps = 0.0005f;

        internal struct Pair
        {
            public int left, right;
        }

        // names[i] and xs[i] of one scope (a section or sub-group, one type); allNames = every name of that type in the
        // avatar, for the letter-series check.
        internal static List<Pair> Find(IList<string> names, IList<float> xs, ICollection<string> allNames)
        {
            var result = new List<Pair>();
            int n = names.Count;
            var used = new bool[n];

            // 1. Mirrored names.
            var byName = new Dictionary<string, List<int>>(StringComparer.Ordinal);
            var order = new List<string>();
            for (int i = 0; i < n; i++)
            {
                string name = names[i] ?? "";
                List<int> list;
                if (!byName.TryGetValue(name, out list))
                {
                    list = new List<int>();
                    byName[name] = list;
                    order.Add(name);
                }
                list.Add(i);
            }
            foreach (string name in order)
            {
                List<int> mine = byName[name], other;
                string mirror = ColliderHelper.MirrorName(name);
                if (mirror == null || mirror == name || used[mine[0]] || !byName.TryGetValue(mirror, out other))
                    continue;
                if (mine.Count != other.Count || used[other[0]])
                    continue;
                for (int k = 0; k < mine.Count; k++)
                    Add(result, used, names, xs, mine[k], other[k]);
            }

            // 2. One char L vs R, exactly one candidate each way.
            for (int i = 0; i < n; i++)
            {
                if (used[i])
                    continue;
                int found = -1, count = 0, pos = -1;
                for (int j = 0; j < n; j++)
                {
                    int p;
                    if (j == i || used[j] || !OneCharSide(names[i], names[j], out p))
                        continue;
                    found = j;
                    pos = p;
                    count++;
                }
                if (count != 1)
                    continue;
                int back = 0;
                for (int j = 0; j < n; j++)
                {
                    int p;
                    if (j != found && !used[j] && OneCharSide(names[found], names[j], out p))
                        back++;
                }
                if (back != 1 || IsLetterSeries(names[i], pos, allNames))
                    continue;
                if (Mathf.Abs(xs[i]) < MiddleEps || Mathf.Abs(xs[found]) < MiddleEps || xs[i] * xs[found] > 0f)
                    continue;
                Add(result, used, names, xs, i, found);
            }
            return result;
        }

        private static void Add(List<Pair> result, bool[] used, IList<string> names, IList<float> xs, int a, int b)
        {
            used[a] = used[b] = true;
            bool aLeft = xs[a] < xs[b] || xs[a] == xs[b] && string.CompareOrdinal(names[a], names[b]) <= 0;
            result.Add(aLeft ? new Pair { left = a, right = b } : new Pair { left = b, right = a });
        }

        // Same length, exactly one different char, and it is L in one name and R in the other.
        private static bool OneCharSide(string a, string b, out int pos)
        {
            pos = -1;
            if (a == null || b == null || a.Length != b.Length)
                return false;
            for (int i = 0; i < a.Length; i++)
            {
                if (a[i] == b[i])
                    continue;
                if (pos >= 0)
                    return false;
                pos = i;
            }
            return pos >= 0 && (a[pos] == 'L' && b[pos] == 'R' || a[pos] == 'R' && b[pos] == 'L');
        }

        // Another capital at that place is a name of the avatar too (Hair_LongK, Hair_LongM): a letter series, no side.
        private static bool IsLetterSeries(string name, int pos, ICollection<string> allNames)
        {
            if (allNames == null)
                return false;
            char[] chars = name.ToCharArray();
            for (char c = 'A'; c <= 'Z'; c++)
            {
                if (c == 'L' || c == 'R')
                    continue;
                chars[pos] = c;
                if (allNames.Contains(new string(chars)))
                    return true;
            }
            return false;
        }
    }
}

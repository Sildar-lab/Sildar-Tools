using System;
using System.Collections.Generic;

namespace Sildar.ComponentTweak.Editor
{
    // The keyword groups of the plan (section "Organize"). A bone name that contains one of the
    // keywords of a group belongs to that group. Anything that matches nothing is "Unsorted".
    // The default table is below; a data asset with its own groups (Organize (Avatar tab)) replaces it.
    internal static class KeywordGroups
    {
        internal const string Unsorted = "Unsorted";

        // The groups in the order they are tried. The first group with a matching keyword wins,
        // so "earring" is found in Accessories before "ear" can match it in Animal.
        // Boobs and Butt come before Body: the areas where people add colliders and add-ons most (dcain, Nov 9).
        internal static readonly string[] GroupNames = { "Hair", "Boobs", "Butt", "Body", "Clothes", "Accessories", "Animal" };

        internal static readonly string[][] Keywords =
        {
            new[] { "hair", "bang", "ponytail", "pigtail", "braid", "ahoge", "pony", "yura" },
            new[] { "boob", "breast", "chest", "oppai", "marshmallow" },
            new[] { "butt", "buttock", "hip" },
            new[] { "thigh", "belly", "jiggle" },
            new[] { "skirt", "dress", "jacket", "hood", "hoodie", "sleeve", "pants", "shorts", "coat", "cape", "ribbon", "bow" },
            new[] { "hat", "cap", "earring", "ring", "necklace", "choker", "chain", "bell", "bag", "headphone", "glasses" },
            new[] { "ear", "tail", "wing", "whisker" }
        };

        // The group name of a bone or object name with the default table (not case sensitive). Empty names go to Unsorted.
        internal static string GroupOf(string name)
        {
            if (string.IsNullOrEmpty(name))
                return Unsorted;

            for (int g = 0; g < GroupNames.Length; g++)
            {
                foreach (string keyword in Keywords[g])
                    if (Matches(name, keyword))
                        return GroupNames[g];
            }
            return Unsorted;
        }

        // Words that contain a keyword but mean something else: "Button" is not a butt.
        private static readonly string[][] NotA = { new[] { "butt", "button" } };

        // Keywords of this many letters or fewer must be a whole word of the name (or the word plus "s"): "ear" is in Ears, not in Pearl.
        private const int ShortKeyword = 3;

        // True when the name has the keyword (not case sensitive). A keyword of letters only is matched against the words of the name
        // (BodyZones.Words: capitals and non-letters split it): a short keyword is a whole word (plus "s"), a longer one is the start
        // of a word, so "wing" is in Wings and "Wing_L" but not in Swing, "tail" is in Tail01 but not in Detail. A keyword with
        // another character (a space, "_") is looked for anywhere in the name. The words of NotA never count.
        internal static bool Matches(string name, string keyword)
        {
            if (string.IsNullOrEmpty(name) || string.IsNullOrEmpty(keyword))
                return false;
            if (!IsLetters(keyword))
                return Contains(name, keyword);
            string k = keyword.ToLowerInvariant();
            foreach (string word in BodyZones.Words(name))
            {
                bool hit = k.Length <= ShortKeyword ? word == k || word == k + "s" : word.StartsWith(k, StringComparison.Ordinal);
                if (!hit)
                    continue;
                bool other = false;
                foreach (string[] pair in NotA)
                    if (pair[0] == k && word.StartsWith(pair[1], StringComparison.Ordinal))
                        other = true;
                if (!other)
                    return true;
            }
            return false;
        }

        private static bool IsLetters(string text)
        {
            foreach (char c in text)
                if (!char.IsLetter(c))
                    return false;
            return true;
        }

        // The old rule: the name contains the keyword anywhere, not counting the words of NotA.
        private static bool Contains(string name, string keyword)
        {
            int at = name.IndexOf(keyword, StringComparison.OrdinalIgnoreCase);
            while (at >= 0)
            {
                bool other = false;
                foreach (string[] pair in NotA)
                    if (string.Equals(pair[0], keyword, StringComparison.OrdinalIgnoreCase)
                        && string.Compare(name, at, pair[1], 0, pair[1].Length, StringComparison.OrdinalIgnoreCase) == 0)
                        other = true;
                if (!other)
                    return true;
                at = name.IndexOf(keyword, at + 1, StringComparison.OrdinalIgnoreCase);
            }
            return false;
        }

        // The default table as editable groups (used when the user first edits the groups).
        internal static List<OrganizeGroup> DefaultGroups()
        {
            var list = new List<OrganizeGroup>();
            for (int g = 0; g < GroupNames.Length; g++)
                list.Add(new OrganizeGroup { name = GroupNames[g], keywords = string.Join(", ", Keywords[g]) });
            return list;
        }

        // The data asset uses its own groups (else the default table).
        internal static bool HasOwnGroups(ComponentTweakProjectData data)
        {
            return data != null && data.groups != null && data.groups.Count > 0;
        }

        // Every group name in order, Unsorted last.
        internal static List<string> AllGroupNames(ComponentTweakProjectData data)
        {
            var names = new List<string>();
            if (HasOwnGroups(data))
            {
                foreach (OrganizeGroup g in data.groups)
                    if (g != null && !string.IsNullOrEmpty(g.name) && g.name != Unsorted && !names.Contains(g.name))
                        names.Add(g.name);
            }
            else
                names.AddRange(GroupNames);
            names.Add(Unsorted);
            return names;
        }

        // The group of a name with the groups of the data asset (or the default table).
        internal static string GroupOf(string name, ComponentTweakProjectData data)
        {
            if (!HasOwnGroups(data))
                return GroupOf(name);
            if (string.IsNullOrEmpty(name))
                return Unsorted;

            foreach (OrganizeGroup g in data.groups)
            {
                if (g == null || string.IsNullOrEmpty(g.name) || string.IsNullOrEmpty(g.keywords))
                    continue;
                foreach (string part in g.keywords.Split(','))
                {
                    string keyword = part.Trim();
                    if (keyword.Length > 0 && Matches(name, keyword))
                        return g.name;
                }
            }
            return Unsorted;
        }

        // The user's pick for a bone path, or null. A pick of a group that no longer exists is ignored.
        internal static string PickOf(string bonePath, ComponentTweakProjectData data)
        {
            if (data == null || data.picks == null || bonePath == null)
                return null;
            foreach (OrganizePick p in data.picks)
            {
                if (p != null && p.bonePath == bonePath)
                    return AllGroupNames(data).Contains(p.group) ? p.group : null;
            }
            return null;
        }

        // The group of a PhysBone: the user's pick first, then the keywords of its bone name.
        internal static string GroupOf(PhysBoneInfo pb, ComponentTweakProjectData data)
        {
            return PickOf(pb.bonePath, data) ?? GroupOf(pb.DisplayName, data);
        }
    }
}

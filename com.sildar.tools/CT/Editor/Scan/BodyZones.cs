using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Sildar.ComponentTweak.Editor
{
    // The body map data: which body part every PhysBone and collider belongs to, from the Humanoid rig.
    // Rules (ClaudeNotes/plans/ct-plan-bodymap.md, never in git, versions 5 and 6):
    // - every bone takes the part of its nearest Humanoid parent (toes -> Foot, fingers -> Wrist, eyes -> Head, tummy -> Hip);
    // - PhysBones on the head are Hair, unless they are ears / elf ears / horns (extras) or face parts;
    // - keywords only for extras, Boobs / Butt (then left / right by position) and clothes / accessories (off the map);
    // - add-ons are off the map. Read only.
    internal sealed class BodyMapData
    {
        public bool humanoid;
        public readonly Dictionary<string, List<PhysBoneInfo>> physBones = new Dictionary<string, List<PhysBoneInfo>>();
        public readonly Dictionary<string, List<ColliderInfo>> colliders = new Dictionary<string, List<ColliderInfo>>();
        public readonly HashSet<string> extrasPresent = new HashSet<string>();
        // Off the map, PhysBones / colliders, by OffNames: clothes, accessories, add-ons, other (no body bone).
        public static readonly string[] OffNames = { "Clothes", "Accessories", "Add-ons", "Other" };
        public readonly Dictionary<string, List<PhysBoneInfo>> offPhysBones = new Dictionary<string, List<PhysBoneInfo>>();
        public readonly Dictionary<string, List<ColliderInfo>> offColliders = new Dictionary<string, List<ColliderInfo>>();
        // Keys ("pb:" / "col:" + path) of the items that are on a part because the user picked it.
        public readonly HashSet<string> picked = new HashSet<string>();

        public int PhysBoneCount(string part) { List<PhysBoneInfo> l; return physBones.TryGetValue(part, out l) ? l.Count : 0; }
        public int ColliderCount(string part) { List<ColliderInfo> l; return colliders.TryGetValue(part, out l) ? l.Count : 0; }
        public int Checks(string part) { List<PhysBoneInfo> l; return physBones.TryGetValue(part, out l) ? l.Sum(p => p.checks) : 0; }
        public int Transforms(string part) { List<PhysBoneInfo> l; return physBones.TryGetValue(part, out l) ? l.Sum(p => p.transforms) : 0; }
    }

    internal static class BodyZones
    {
        public const string Ears = "Ears", ElfEars = "Elf ears", Tail = "Tail", Wings = "Wings", Horns = "Horns";
        public static readonly string[] Extras = { Ears, ElfEars, Tail, Wings, Horns };

        // The name the window shows for a part. Only Ears differs ("A. ears" = animal ears, so it is not confused with Elf ears);
        // the part key stays "Ears" (it names the Organize group and the map data).
        public static string Label(string part) => part == Ears ? "A. ears" : part;

        // Every part, in body order (the 'Set body part' list).
        public static readonly string[] AllParts =
        {
            "Head", "Hair", Ears, "Ear L", "Ear R", ElfEars, Horns, "Neck",
            "Shoulder L", "Shoulder R", "Arm L", "Arm R", "Elbow L", "Elbow R", "Wrist L", "Wrist R",
            "Chest", "Boobs", "Boob L", "Boob R", "Back", Wings, "Spine", "Lower back", "Hip", "Butt", "Butt L", "Butt R", Tail,
            "Leg L", "Leg R", "Knee L", "Knee R", "Foot L", "Foot R"
        };

        // Body-part buckets of the Avatar tab's Colliders section (sub-headers), in order. Off-map = no part, off the map.
        public const string OffMap = "Off-map";
        public static readonly string[] Buckets = { "Head", "Torso", "Arms", "Legs", OffMap };
        private static readonly Dictionary<string, string> BucketOfBase = new Dictionary<string, string>
        {
            { "Head", "Head" }, { "Hair", "Head" }, { Ears, "Head" }, { "Ear", "Head" }, { ElfEars, "Head" }, { Horns, "Head" }, { "Neck", "Head" },
            { "Chest", "Torso" }, { "Boobs", "Torso" }, { "Boob", "Torso" }, { "Back", "Torso" }, { Wings, "Torso" }, { "Spine", "Torso" },
            { "Lower back", "Torso" }, { "Hip", "Torso" }, { "Butt", "Torso" }, { Tail, "Torso" },
            { "Shoulder", "Arms" }, { "Arm", "Arms" }, { "Elbow", "Arms" }, { "Wrist", "Arms" },
            { "Leg", "Legs" }, { "Knee", "Legs" }, { "Foot", "Legs" }
        };

        // The bucket of a body part ("Arm L" -> Arms); unknown parts and null -> Off-map.
        public static string BucketOf(string part)
        {
            if (string.IsNullOrEmpty(part))
                return OffMap;
            string b = part.EndsWith(" L") || part.EndsWith(" R") ? part.Substring(0, part.Length - 2) : part;
            string bucket;
            return BucketOfBase.TryGetValue(b, out bucket) ? bucket : OffMap;
        }

        // The bucket of a collider on the map: its first part in AllParts order, else Off-map.
        public static string BucketOf(BodyMapData map, ColliderInfo c)
        {
            if (map != null)
                foreach (string part in AllParts)
                {
                    List<ColliderInfo> list;
                    if (map.colliders.TryGetValue(part, out list) && list.Contains(c))
                        return BucketOf(part);
                }
            return OffMap;
        }

        // Pairs that show as ONE part when everything on them comes from one root bone in the middle (see MergePairs).
        public static readonly string[][] Pairs = { new[] { "Boob", "Boobs" }, new[] { "Butt", "Butt" }, new[] { "Ear", Ears } };

        public static string KeyOf(PhysBoneInfo pb) { return "pb:" + (pb.bonePath ?? ""); }
        public static string KeyOf(ColliderInfo c) { return "col:" + (c.objectPath ?? ""); }

        // The user's pick for a key, or null.
        public static string PickFor(ComponentTweakProjectData data, string key)
        {
            if (data == null || data.zonePicks == null)
                return null;
            foreach (ZonePick z in data.zonePicks)
                if (z != null && z.key == key && !string.IsNullOrEmpty(z.part))
                    return z.part;
            return null;
        }

        private static readonly string[] ClothesWords = { "top", "cloth", "shirt", "strap", "coat", "hood", "skirt", "pants", "sleeve", "dress", "jacket", "ribbon", "bra", "sock" };
        private static readonly string[] AccessoryWords = { "leash", "shackle", "cuff", "bell", "hat", "choker", "chain", "earring", "necklace", "cross", "bag", "glasses" };
        private static readonly string[] BodyWords = { "tail", "ear", "wing", "horn", "tummy", "belly", "jiggle", "thigh", "hip", "boob", "breast", "butt" };
        private static readonly string[] FaceWords = { "tongue", "eye", "jaw", "cheek", "mouth", "teeth", "contact" };

        // hiddenExtras: extras the user switched off; their parts count in the body part under them.
        public static BodyMapData Build(ScanResult scan, ComponentTweakProjectData data, ICollection<string> hiddenExtras)
        {
            var result = new BodyMapData();
            if (scan == null || scan.avatar == null)
                return result;
            var rig = new Rig(scan.avatar);
            result.humanoid = rig.ok;

            foreach (PhysBoneInfo pb in scan.physBones)
            {
                Transform root = pb.chainRoot;
                string objectName = pb.component != null ? pb.component.gameObject.name : "";
                List<Vector3> points = root != null ? root.GetComponentsInChildren<Transform>(true).Select(t => t.position).ToList() : new List<Vector3>();
                if (Picked(result, result.physBones, pb, KeyOf(pb), data))
                    continue;
                Place(result.physBones, result.offPhysBones, result.extrasPresent, pb, rig, root, root != null ? root.name : pb.DisplayName,
                      objectName, pb.isAddon || pb.addonEdit, points, data, hiddenExtras);
            }
            foreach (ColliderInfo c in scan.colliders)
            {
                Transform bone = c.rootTransform;
                // The collider's offset is in its Root Transform's space (Snezha's Breast_L object sits right of the middle;
                // its root Boob_L is left).
                Vector3 center = c.component != null ? (bone != null ? bone : c.component.transform).TransformPoint(c.component.position)
                    : (bone != null ? bone.position : Vector3.zero);
                string objectName = c.component != null ? c.component.gameObject.name : "";
                if (Picked(result, result.colliders, c, KeyOf(c), data))
                    continue;
                Place(result.colliders, result.offColliders, result.extrasPresent, c, rig, bone, objectName.Length > 0 ? objectName : c.DisplayName,
                      bone != null ? bone.name : "", c.isAddon || c.addonEdit, new List<Vector3> { center }, data, hiddenExtras);
            }
            MergePairs(result.physBones);
            MergePairs(result.colliders);
            return result;
        }

        // A user pick wins: the item goes to that part (an extra counts as present).
        private static bool Picked<T>(BodyMapData result, Dictionary<string, List<T>> parts, T item, string key, ComponentTweakProjectData data)
        {
            string part = PickFor(data, key);
            if (part == null)
                return false;
            if (Extras.Contains(part))
                result.extrasPresent.Add(part);
            if (part.StartsWith("Ear ", StringComparison.Ordinal))
                result.extrasPresent.Add(Ears);
            List<T> list;
            if (!parts.TryGetValue(part, out list))
            {
                list = new List<T>();
                parts[part] = list;
            }
            list.Add(item);
            result.picked.Add(key);
            return true;
        }

        private static void Place<T>(Dictionary<string, List<T>> parts, Dictionary<string, List<T>> off, HashSet<string> extras, T item, Rig rig, Transform bone,
                                     string name, string objectName, bool isAddon, List<Vector3> points, ComponentTweakProjectData data,
                                     ICollection<string> hiddenExtras)
        {
            int offIndex;
            string extra;
            List<string> extraParts;
            List<string> where = PartsOf(rig, bone, name, objectName, isAddon, points, data, out offIndex, out extra, out extraParts);
            // An extra shows on its own part (an add-on extra too, like VRCFury wings); switched off it falls back to `where`
            // (for an add-on that is off the map).
            if (extra != null)
            {
                extras.Add(extra);
                if (hiddenExtras == null || !hiddenExtras.Contains(extra))
                    where = extraParts;
            }
            // Off the map: kept by kind ("Clothes", ...) in 'off', so the body map can filter the list by it too.
            Dictionary<string, List<T>> target = where == null ? off : parts;
            if (where == null)
                where = One(BodyMapData.OffNames[offIndex]);
            foreach (string part in where)
            {
                List<T> list;
                if (!target.TryGetValue(part, out list))
                {
                    list = new List<T>();
                    target[part] = list;
                }
                list.Add(item);
            }
        }

        // The body part(s) of one item, or null when it is off the map (offIndex says why). extra: the extra it is
        // (the returned parts are then the body part it falls back to when the extra is switched off).
        private static List<string> PartsOf(Rig rig, Transform bone, string name, string objectName, bool isAddon, List<Vector3> points,
                                            ComponentTweakProjectData data, out int offIndex, out string extra, out List<string> extraParts)
        {
            offIndex = 3;
            extra = null;
            extraParts = null;
            string n = (name ?? "").ToLowerInvariant();
            if (isAddon)
            {
                // Add-ons are off the map (shown, never changed), except body extras by name: they still show on the extra
                // (Snezha's 'Cyber Wings' add-on, linked to the armature at upload).
                offIndex = 2;
                string addonExtra = ExtraByName(name);
                if (addonExtra != null)
                {
                    extra = addonExtra;
                    extraParts = addonExtra == Ears ? new List<string> { "Ear L", "Ear R" } : One(addonExtra);
                    return null;
                }
                // A Modular Avatar Merge Armature add-on that is part of the body (not clothes or an accessory): placed by the
                // bone it merges into (still an add-on: shown, never changed).
                Transform merged = rig.ok ? MergedBone(bone, rig.Root) : null;
                return merged != null ? PartsOf(rig, merged, name, objectName, false, points, data, out _, out extra, out extraParts) : null;
            }
            string on = (objectName ?? "").ToLowerInvariant();
            string group = KeywordGroups.GroupOf(name, data);
            // Body words are words of the name: "earring" is no "ear", "Pearl" no "ear", "Button" no "butt" (earrings are accessories).
            bool bodyWord = group == "Hair" || group == "Boobs" || group == "Butt" || IsBodyWord(name);
            if (!bodyWord && (Has(n, ClothesWords) || group == "Clothes" || (group == KeywordGroups.Unsorted && Has(on, ClothesWords))))
            {
                offIndex = 0;
                return null;
            }
            if (!bodyWord && (Has(n, AccessoryWords) || group == "Accessories" || (group == KeywordGroups.Unsorted && Has(on, AccessoryWords))))
            {
                offIndex = 1;
                return null;
            }
            if (!rig.ok || bone == null)
                return null;
            HumanBodyBones human;
            Transform humanBone = rig.Nearest(bone, out human);
            if (humanBone == null)
                return null;

            Vector3 avg = Vector3.zero;
            foreach (Vector3 p in points)
                avg += rig.Local(p);
            if (points.Count > 0)
                avg /= points.Count;
            float dz = avg.z - rig.Local(humanBone.position).z;
            string h = human.ToString();
            List<string> sides = h.StartsWith("Left", StringComparison.Ordinal) ? One("L")
                : h.StartsWith("Right", StringComparison.Ordinal) ? One("R") : rig.Sides(avg);

            if (human == HumanBodyBones.Head || human == HumanBodyBones.Jaw || human == HumanBodyBones.LeftEye || human == HumanBodyBones.RightEye)
            {
                if (KeywordGroups.Matches(name, "elf")) { extra = ElfEars; extraParts = One(ElfEars); return One("Head"); }
                if (KeywordGroups.Matches(name, "ear")) { extra = Ears; extraParts = Named("Ear", rig.Sides(avg)); return One("Head"); }
                if (KeywordGroups.Matches(name, "horn")) { extra = Horns; extraParts = One(Horns); return One("Head"); }
                // The bone's own name says nothing (BLCKCATL1_2) but a parent may: "CatEars_Root" (whole words, so "Pearl" is no ear).
                string parentKind = KindFromParents(bone, humanBone);
                if (parentKind == "elf") { extra = ElfEars; extraParts = One(ElfEars); return One("Head"); }
                if (parentKind == "ear") { extra = Ears; extraParts = Named("Ear", rig.Sides(avg)); return One("Head"); }
                if (parentKind == "horn") { extra = Horns; extraParts = One(Horns); return One("Head"); }
                return Has(n, FaceWords) ? One("Head") : One("Hair");
            }
            if (human == HumanBodyBones.Neck)
                return One("Neck");
            if (KeywordGroups.Matches(name, "wing"))
            {
                extra = Wings;
                extraParts = One(Wings);
                return One("Back");
            }
            if (KeywordGroups.Matches(name, "tail")) // "Ponytail" / "Pigtail" / "Detail" are not a tail: no word starts with it
            {
                extra = Tail;
                extraParts = One(Tail);
                return Named("Butt", rig.Sides(avg));
            }
            switch (human)
            {
                case HumanBodyBones.Chest:
                case HumanBodyBones.UpperChest:
                    if (group == "Boobs")
                    {
                        // 'chest' is a breast keyword, but an item in the middle named only like the chest is the chest
                        // (Snezha's 'Chest' collider counted on both breasts).
                        List<string> boobSides = rig.Sides(avg);
                        if (boobSides.Count == 2 && !Has(n, new[] { "boob", "breast", "oppai", "marshmallow" }))
                            return dz < -0.01f ? One("Back") : One("Chest");
                        return Named("Boob", boobSides);
                    }
                    return dz < -0.01f ? One("Back") : One("Chest");
                case HumanBodyBones.Spine:
                    return dz < -0.01f ? One("Lower back") : One("Spine");
                case HumanBodyBones.Hips:
                    return group == "Butt" || dz < -0.02f ? Named("Butt", rig.Sides(avg)) : One("Hip");
                case HumanBodyBones.LeftUpperLeg:
                case HumanBodyBones.RightUpperLeg:
                    return group == "Butt" ? Named("Butt", sides) : Named("Leg", sides);
                case HumanBodyBones.LeftLowerLeg:
                case HumanBodyBones.RightLowerLeg:
                    return Named("Knee", sides);
                case HumanBodyBones.LeftFoot:
                case HumanBodyBones.RightFoot:
                case HumanBodyBones.LeftToes:
                case HumanBodyBones.RightToes:
                    return Named("Foot", sides);
                case HumanBodyBones.LeftShoulder:
                case HumanBodyBones.RightShoulder:
                    return Named("Shoulder", sides);
                case HumanBodyBones.LeftUpperArm:
                case HumanBodyBones.RightUpperArm:
                    return Named("Arm", sides);
                case HumanBodyBones.LeftLowerArm:
                case HumanBodyBones.RightLowerArm:
                    return Named("Elbow", sides);
                default:
                    return Named("Wrist", sides); // hands and every finger bone
            }
        }

        private static List<string> One(string part) { return new List<string> { part }; }

        // MA Merge Armature: the avatar bone an add-on bone merges into (the same names, without the add-on's prefix and
        // suffix, under the merge target), or the deepest one that exists; null when the bone is not under a Merge Armature.
        // exact: null unless every name exists (MA merges the bone into that avatar bone; otherwise it is a new bone).
        internal static Transform MergedBone(Transform bone, Transform avatarRoot, bool exact = false)
        {
            for (Transform t = bone; t != null && t != avatarRoot; t = t.parent)
            {
                MonoBehaviour merge = t.GetComponents<MonoBehaviour>().FirstOrDefault(c => c != null && c.GetType().Name == "ModularAvatarMergeArmature");
                if (merge == null)
                    continue;
                string targetPath, prefix, suffix;
                using (var so = new UnityEditor.SerializedObject(merge))
                {
                    targetPath = so.FindProperty("mergeTarget.referencePath")?.stringValue ?? "";
                    prefix = so.FindProperty("prefix")?.stringValue ?? "";
                    suffix = so.FindProperty("suffix")?.stringValue ?? "";
                }
                Transform target = targetPath.Length > 0 ? avatarRoot.Find(targetPath) : null;
                if (target == null)
                    return null;
                var names = new List<string>();
                for (Transform u = bone; u != t; u = u.parent)
                {
                    string n = u.name;
                    if (prefix.Length > 0 && n.StartsWith(prefix, StringComparison.Ordinal)) n = n.Substring(prefix.Length);
                    if (suffix.Length > 0 && n.EndsWith(suffix, StringComparison.Ordinal)) n = n.Substring(0, n.Length - suffix.Length);
                    names.Insert(0, n);
                }
                Transform found = null, current = target;
                foreach (string n in names)
                {
                    current = current.Find(n);
                    if (current == null)
                        return exact ? null : found;
                    found = current;
                }
                return found;
            }
            return null;
        }

        // The extra a name points to (for add-ons, which have no Humanoid bone to go by), or null.
        internal static string ExtraByName(string name)
        {
            if (KeywordGroups.Matches(name, "wing")) return Wings;
            if (KeywordGroups.Matches(name, "horn")) return Horns;
            if (KeywordGroups.Matches(name, "tail")) return Tail;
            if (KeywordGroups.Matches(name, "elf")) return ElfEars;
            if (KeywordGroups.Matches(name, "ear")) return Ears;
            return null;
        }

        // True when a word of the name is one of the body words (tail, ear, wing, hip, ...). Whole words, so Pearl / Swing / Button / Detail are none.
        internal static bool IsBodyWord(string name)
        {
            foreach (string w in BodyWords)
                if (KeywordGroups.Matches(name, w))
                    return true;
            return false;
        }

        // The kind ("elf", "ear", "horn") named by an object between the bone and its humanoid bone, or null. Own name first is the caller's job.
        internal static string KindFromParents(Transform bone, Transform humanBone)
        {
            if (bone == humanBone) // the humanoid bone itself: nothing between it and itself (the walk would climb to the scene root)
                return null;
            for (Transform t = bone != null ? bone.parent : null; t != null && t != humanBone; t = t.parent)
            {
                string kind = KindOfName(t.name);
                if (kind != null)
                    return kind;
            }
            return null;
        }

        // Whole words only: "CatEars_Root" -> ear, "Pearl" / "Heart" / "Earring" -> none.
        internal static string KindOfName(string name)
        {
            List<string> words = Words(name);
            if (words.Contains("elf"))
                return "elf";
            if (words.Contains("ear") || words.Contains("ears"))
                return "ear";
            if (words.Contains("horn") || words.Contains("horns"))
                return "horn";
            return null;
        }

        // Lower-case words of a name: split at anything that is not a letter and at a capital after a small letter (CatEars -> cat, ears).
        internal static List<string> Words(string name)
        {
            var words = new List<string>();
            var sb = new System.Text.StringBuilder();
            string text = name ?? "";
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (!char.IsLetter(c))
                {
                    if (sb.Length > 0) { words.Add(sb.ToString().ToLowerInvariant()); sb.Length = 0; }
                    continue;
                }
                if (sb.Length > 0 && char.IsUpper(c) && char.IsLower(text[i - 1]))
                {
                    words.Add(sb.ToString().ToLowerInvariant());
                    sb.Length = 0;
                }
                sb.Append(c);
            }
            if (sb.Length > 0)
                words.Add(sb.ToString().ToLowerInvariant());
            return words;
        }

        // A pair (Boob, Butt, Ear) becomes ONE part ('Boobs', 'Butt', 'Ears') when every item on it is on both sides
        // (a root bone in the middle). As soon as there are separate left / right items it stays L / R; items picked
        // onto the merged part then count on both sides.
        private static void MergePairs<T>(Dictionary<string, List<T>> parts)
        {
            foreach (string[] pair in Pairs)
            {
                List<T> left, right, merged;
                parts.TryGetValue(pair[0] + " L", out left);
                parts.TryGetValue(pair[0] + " R", out right);
                parts.TryGetValue(pair[1], out merged);
                if (left == null && right == null)
                    continue;
                bool sameItems = left != null && right != null && left.Count == right.Count && new HashSet<T>(left).SetEquals(right);
                if (sameItems)
                {
                    var all = new List<T>(left);
                    if (merged != null)
                        all.AddRange(merged.Where(m => !all.Contains(m)));
                    parts.Remove(pair[0] + " L");
                    parts.Remove(pair[0] + " R");
                    parts[pair[1]] = all;
                    continue;
                }
                if (merged != null)
                {
                    foreach (string side in new[] { " L", " R" })
                    {
                        List<T> list;
                        if (!parts.TryGetValue(pair[0] + side, out list))
                        {
                            list = new List<T>();
                            parts[pair[0] + side] = list;
                        }
                        list.AddRange(merged.Where(m => !list.Contains(m)));
                    }
                    parts.Remove(pair[1]);
                }
            }
        }

        // True when this pair shows as one merged part in these parts.
        public static bool IsMerged<T>(Dictionary<string, List<T>> parts, string pairBase)
        {
            foreach (string[] pair in Pairs)
                if (pair[0] == pairBase)
                    return parts.ContainsKey(pair[1]) && !parts.ContainsKey(pair[0] + " L") && !parts.ContainsKey(pair[0] + " R");
            return false;
        }

        private static List<string> Named(string part, List<string> sides)
        {
            return sides.Select(s => part + " " + s).ToList();
        }

        private static bool Has(string text, string[] words)
        {
            foreach (string w in words)
                if (text.Contains(w))
                    return true;
            return false;
        }

        // The avatar's Humanoid bone transforms (empty for a non-humanoid avatar). Used by the Avatar tab's sub-groups.
        internal static HashSet<Transform> HumanoidBones(GameObject avatar)
        {
            return avatar != null ? new HashSet<Transform>(new Rig(avatar).Bones) : new HashSet<Transform>();
        }

        // The avatar's Humanoid bones, and left / right / both by position (the character's own sides).
        private sealed class Rig
        {
            public readonly bool ok;
            private readonly Transform root;
            private readonly Dictionary<Transform, HumanBodyBones> bones = new Dictionary<Transform, HumanBodyBones>();
            private readonly float hipsX;
            private readonly float leftSign = 1f;

            public Transform Root { get { return root; } }
            public IEnumerable<Transform> Bones { get { return bones.Keys; } }

            public Rig(GameObject avatar)
            {
                root = avatar.transform;
                Animator animator = avatar.GetComponent<Animator>();
                if (animator == null || !animator.isHuman)
                    return;
                foreach (HumanBodyBones b in Enum.GetValues(typeof(HumanBodyBones)))
                {
                    if (b == HumanBodyBones.LastBone)
                        continue;
                    Transform t = animator.GetBoneTransform(b);
                    if (t != null && !bones.ContainsKey(t))
                        bones[t] = b;
                }
                Transform hips = animator.GetBoneTransform(HumanBodyBones.Hips);
                Transform leftLeg = animator.GetBoneTransform(HumanBodyBones.LeftUpperLeg);
                if (hips == null)
                    return;
                hipsX = Local(hips.position).x;
                if (leftLeg != null)
                    leftSign = Mathf.Sign(Local(leftLeg.position).x - hipsX);
                ok = true;
            }

            public Vector3 Local(Vector3 world) { return root.InverseTransformPoint(world); }

            public Transform Nearest(Transform t, out HumanBodyBones bone)
            {
                for (Transform p = t; p != null && p != root; p = p.parent)
                    if (bones.TryGetValue(p, out bone))
                        return p;
                bone = HumanBodyBones.LastBone;
                return null;
            }

            // A position left of the middle -> L, right -> R, about in the middle -> both.
            public List<string> Sides(Vector3 local)
            {
                float dx = (local.x - hipsX) * leftSign;
                if (dx > 0.015f) return new List<string> { "L" };
                if (dx < -0.015f) return new List<string> { "R" };
                return new List<string> { "L", "R" };
            }
        }
    }
}

using System.Collections.Generic;
using UnityEngine;

namespace Sildar.ComponentTweak.Editor
{
    // What Organize would do with each PhysBone and collider: which group or folder it goes to,
    // the name of its new object, and whether it can move. Read only: nothing here changes the avatar.
    internal enum MoveState { Ready, Organized, Blocked }

    internal sealed class OrganizeEntry
    {
        public PhysBoneInfo pb;
        public ColliderInfo col;
        public string group;      // PhysBones: the group. Colliders: null (flat list under the collider container).
        public bool picked;       // The group is the user's own choice.
        public string targetName; // e.g. "PB Ponytail_Root" / "COL Hips"
        public MoveState state;
        public string reason;     // Why it is blocked (or already organized).
        public bool regroup;      // Already organized, but in another group folder: Move puts it in its group.
        public string addon;      // Add-on part: the prefab name. Listed in "Add-ons / <prefab>", never moved, no keyword group.
        public string moveBlocker; // Already organized, but something uses its object (toggle, animation, MA / VRCFury): no regroup, Move back leaves it.

        public Component Component { get { return pb != null ? (Component)pb.component : col != null ? col.component : null; } }
        public string DisplayName { get { return pb != null ? pb.DisplayName : col != null ? col.DisplayName : "?"; } }
    }

    internal sealed class OrganizePlan
    {
        public readonly List<OrganizeEntry> physBones = new List<OrganizeEntry>();
        public readonly List<OrganizeEntry> colliders = new List<OrganizeEntry>();
        public string animationError;

        public int Count(List<OrganizeEntry> list, MoveState state)
        {
            int n = 0;
            foreach (OrganizeEntry e in list)
                if (e.state == state) n++;
            return n;
        }

        public int RegroupCount
        {
            get
            {
                int n = 0;
                foreach (OrganizeEntry e in physBones)
                    if (e.regroup) n++;
                return n;
            }
        }
    }

    internal static class OrganizePlanner
    {
        // Names of the containers under the avatar root and of the moved objects.
        internal const string PhysBoneRootName = "CT PhysBones";
        internal const string ColliderRootName = "CT Colliders";
        internal const string PhysBonePrefix = "PB ";
        internal const string ColliderPrefix = "COL ";

        internal static OrganizePlan Build(ScanResult scan, ComponentTweakProjectData data)
        {
            var plan = new OrganizePlan();
            if (scan == null || scan.avatar == null)
                return plan;

            SafetyChecks safety = SafetyChecks.For(scan);
            plan.animationError = safety.animationError;

            var usedNames = new Dictionary<string, HashSet<string>>();
            foreach (PhysBoneInfo pb in scan.physBones)
            {
                var e = new OrganizeEntry { pb = pb };
                if ((pb.isAddon || pb.addonEdit) && !string.IsNullOrEmpty(pb.addonName))
                {
                    e.addon = pb.addonName;
                    e.targetName = PhysBonePrefix + pb.DisplayName;
                    SetState(e, scan.avatar, pb.component, pb.component != null ? safety.PhysBoneBlocker(pb, true) : null);
                    BlockEditedAddon(e, pb.addonEdit);
                    plan.physBones.Add(e);
                    continue;
                }
                string pick = KeywordGroups.PickOf(pb.bonePath, data);
                e.picked = pick != null;
                e.group = pick ?? KeywordGroups.GroupOf(pb.DisplayName, data);
                if (pick == null && e.group == KeywordGroups.Unsorted)
                    e.group = ParentGroup(pb, scan, data) ?? e.group;
                e.targetName = UniqueName(PhysBonePrefix + pb.DisplayName, e.group, usedNames);
                SetState(e, scan.avatar, pb.component, pb.component != null ? safety.PhysBoneBlocker(pb, true) : null);
                if (e.state == MoveState.Organized)
                {
                    Transform folder = pb.component.transform.parent;
                    if (folder != null && folder.name != e.group && e.moveBlocker == null)
                    {
                        e.regroup = true;
                        e.reason = "Organized in '" + folder.name + "'. Move puts it in '" + e.group + "'.";
                    }
                }
                else if (e.state == MoveState.Ready && pb.chainRoot == null)
                    Block(e, "It has no bone.");
                else if (e.state == MoveState.Ready && pb.chainRoot == scan.avatar.transform)
                    Block(e, "Its bone is the avatar root.");
                plan.physBones.Add(e);
            }

            foreach (ColliderInfo c in scan.colliders)
            {
                var e = new OrganizeEntry { col = c };
                if ((c.isAddon || c.addonEdit) && !string.IsNullOrEmpty(c.addonName))
                    e.addon = c.addonName;
                e.targetName = UniqueName(ColliderPrefix + c.DisplayName, "", usedNames);
                SetState(e, scan.avatar, c.component, c.component != null ? safety.ColliderBlocker(c, true) : null);
                BlockEditedAddon(e, c.addonEdit && e.addon != null);
                if (e.state == MoveState.Ready && c.rootTransform == scan.avatar.transform)
                    Block(e, "It sits on the avatar root.");
                plan.colliders.Add(e);
            }
            return plan;
        }

        // The group of a PhysBone with no keyword match: the group of the nearest parent PhysBone, a PhysBone whose bone is above
        // this one (a hair clip under a hair chain). Only a bone that is itself a PhysBone root counts, never a bone name on the
        // path ("Chest" would put hair under Boobs). Null when no parent PhysBone has a group (audit C4).
        internal static string ParentGroup(PhysBoneInfo pb, ScanResult scan, ComponentTweakProjectData data)
        {
            if (pb == null || pb.chainRoot == null || scan == null || scan.avatar == null)
                return null;
            Transform stop = scan.avatar.transform;
            for (Transform t = pb.chainRoot.parent; t != null && t != stop; t = t.parent)
            {
                foreach (PhysBoneInfo other in scan.physBones)
                {
                    if (other == pb || other.chainRoot != t)
                        continue;
                    string g = KeywordGroups.PickOf(other.bonePath, data) ?? KeywordGroups.GroupOf(other.DisplayName, data);
                    if (g != KeywordGroups.Unsorted)
                        return g;
                }
            }
            return null;
        }

        // Already organized, then the shared safety checks, then an inactive object (Organize only).
        private static void SetState(OrganizeEntry e, GameObject avatar, Component component, string blocker)
        {
            e.state = MoveState.Ready;
            if (component == null)
            {
                Block(e, "The component is missing.");
                return;
            }
            if (IsOrganized(component.transform, avatar.transform))
            {
                e.state = MoveState.Organized;
                e.reason = "Already in a Component Tweak container.";
                // The same safety checks as a first move: Change group and Move back move it too (audit CT-AVATAR-1).
                if (blocker != null)
                {
                    e.moveBlocker = blocker;
                    e.reason = "Already in a Component Tweak container. It stays there: " + blocker;
                }
                return;
            }
            if (blocker != null)
            {
                Block(e, blocker + " Moving it would break that.");
                return;
            }
            if (!component.gameObject.activeInHierarchy)
                Block(e, "Its object is off; moving it would turn it on.");
        }

        // An edited add-on ("Edit this add-on") is changed in place only: moving its components would change what the add-on
        // merges. Set after SetState, which would overwrite it.
        private static void BlockEditedAddon(OrganizeEntry e, bool edited)
        {
            if (edited && e.state != MoveState.Organized)
                Block(e, "Part of the add-on '" + e.addon + "' (edited). Organize never moves it.");
        }

        private static void Block(OrganizeEntry e, string reason)
        {
            e.state = MoveState.Blocked;
            e.reason = reason;
        }

        // The component sits under one of the containers (a direct child of the avatar root).
        internal static bool IsOrganized(Transform t, Transform avatar)
        {
            for (Transform p = t; p != null && p != avatar; p = p.parent)
            {
                if (p.parent == avatar && (p.name == PhysBoneRootName || p.name == ColliderRootName))
                    return true;
            }
            return false;
        }

        // A name not used yet in that folder: "PB Tail", "PB Tail 2", ...
        private static string UniqueName(string name, string folder, Dictionary<string, HashSet<string>> used)
        {
            HashSet<string> names;
            if (!used.TryGetValue(folder ?? "", out names))
            {
                names = new HashSet<string>();
                used[folder ?? ""] = names;
            }
            string result = name;
            for (int i = 2; names.Contains(result); i++)
                result = name + " " + i;
            names.Add(result);
            return result;
        }
    }
}

using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using VRC.Dynamics;

namespace Sildar.ComponentTweak.Editor
{
    // The six safe Clean rules (plan M3). Read only: it lists what Clean would change and what that saves.
    // New rules only at the end (the values are used as indexes into RuleTitles / RuleHelp). The last four are Ask rules (M4a).
    internal enum CleanRule
    {
        UnusedCollider, EmptySlot, BrokenReference, DuplicateCollider, EmptyPhysBone, EmptyFolder,
        IsAnimated, DeadPhysBone, UnreachableCollider, RedundantCollider,
        OverlappingPhysBones, EndBones, TinyTips,
        ParameterUnread,
        NoMesh
    }

    internal sealed class CleanFinding
    {
        public CleanRule rule;
        public string key;        // Stable id (for the ticks across rescans).
        public string name;       // Row name.
        public string path;       // Object path (tooltip).
        public Object pingTarget;
        public string action;     // What Clean does (short, shown in the row).
        public string detail;     // Extra detail for the tooltip and the Clean report, or null.
        public string blocked;    // Why it can't be ticked, or null.
        public bool ask;          // An Ask rule: never ticked by default.
        public string origin;     // Group in the Clean tab: the add-on's name, "Avatar" (own PhysBones, folders) or "Colliders" (own colliders).

        // What the change is applied to.
        public VRCPhysBoneBase pb;                // EmptySlot, BrokenReference (PhysBone), EmptyPhysBone, IsAnimated, DeadPhysBone,
                                                  // Unreachable / Redundant (the list it is removed from)
        public VRCPhysBoneColliderBase collider;  // UnusedCollider, DuplicateCollider (the one removed), BrokenReference (collider),
                                                  // Unreachable / Redundant (the entry removed from pb's list)
        public VRCPhysBoneColliderBase keep;      // DuplicateCollider: the one that stays
        public GameObject folder;                 // EmptyFolder
        public List<Transform> ignore;            // Overlapping / EndBones / TinyTips: transforms added to pb's Ignore Transforms
        public int ignoredCount;                  // How many chain transforms those ignores take out of pb's chain
        public Vector3 endpoint;                  // EndBones: the new Endpoint Position
        public bool removePb;                     // Overlapping with the same root: remove pb instead
        public List<VRCPhysBoneColliderBase> alsoColliders; // NoMesh: colliders only pb uses, removed with it

        // Filled by CleanFinder.Preview for this finding alone.
        public int[] saves = new int[4];
    }

    internal sealed class CleanScan
    {
        public readonly List<CleanFinding> findings = new List<CleanFinding>();
        public string animationError;
    }

    internal static partial class CleanFinder
    {
        internal static readonly string[] RuleTitles =
        {
            "Unused colliders", "Empty or repeated collider slots", "Broken references", "Duplicate colliders", "Empty PhysBones", "Empty folders",
            "Is Animated not needed", "Dead PhysBones", "Unreachable colliders", "Redundant colliders",
            "Overlapping PhysBones", "End bones", "Tiny tips",
            "Parameter nothing reads",
            "PhysBones that move no mesh"
        };

        // RuleTitles for a count of 1, same order ("1 unused collider" in the Clean confirm dialog).
        internal static readonly string[] RuleTitlesOne =
        {
            "Unused collider", "Empty or repeated collider slot", "Broken reference", "Duplicate collider", "Empty PhysBone", "Empty folder",
            "Is Animated not needed", "Dead PhysBone", "Unreachable collider", "Redundant collider",
            "Overlapping PhysBone", "End bone", "Tiny tip",
            "Parameter nothing reads",
            "PhysBone that moves no mesh"
        };

        internal static readonly string[] RuleHelp =
        {
            "No PhysBone uses these colliders. Stats stay the same.",
            "Empty list entries, or a collider listed twice (it costs twice).",
            "References outside the avatar, or empty Ignore entries.",
            "Same collider twice (bone, shape, size). Lists use the one that stays.",
            "PhysBones with nothing to move.",
            "Empty Component Tweak containers.",
            "Ask: Is Animated is on, but nothing animates these bones. Off saves a little CPU.",
            "Ask: Off, and nothing ever turns it on. VRChat still counts it.",
            "Ask: The chain can't reach this collider (in this pose: test in Play mode).",
            "Ask: Fully inside another collider on the same bone, so it adds nothing.",
            "Ask: Two PhysBones move the same bones. The outer one skips the inner chain.",
            "Ask: Unused tip bones. An Endpoint of the same length replaces them.",
            "Ask: The tips of a very thin chain follow their parent. Fewer bones, a bit stiffer.",
            "Ask: The PhysBone has a Parameter, but no animator layer or expression parameter reads it. Clearing the field saves parameter bits. OSC tools may still read it by name.",
            "Ask: No mesh is weighted to any bone this PhysBone moves (often left over from a removed outfit or hair). Removing it changes nothing you see, unless something else follows these bones. The bones stay; colliders only it uses go with it."
        };

        internal const string OriginAvatar = "Avatar";
        internal const string OriginColliders = "Colliders";

        // The add-on name the scan detected (an edited add-on keeps it), else the Avatar group.
        internal static string OriginOf(PhysBoneInfo p)
        {
            return p != null && !string.IsNullOrEmpty(p.addonName) ? p.addonName : OriginAvatar;
        }

        internal static string OriginOf(ColliderInfo c)
        {
            return c != null && !string.IsNullOrEmpty(c.addonName) ? c.addonName : OriginColliders;
        }

        // A finding that changes a PhysBone (also a collider entry in its list) belongs to that PhysBone; one that
        // only touches a collider belongs to the collider; a folder is the avatar's.
        private static void SetOrigins(ScanResult scan, List<CleanFinding> findings)
        {
            var pbs = new Dictionary<VRCPhysBoneBase, PhysBoneInfo>();
            foreach (PhysBoneInfo p in scan.physBones)
                if (p.component != null)
                    pbs[p.component] = p;
            var cols = new Dictionary<VRCPhysBoneColliderBase, ColliderInfo>();
            foreach (ColliderInfo c in scan.colliders)
                if (c.component != null)
                    cols[c.component] = c;
            foreach (CleanFinding f in findings)
            {
                PhysBoneInfo p;
                ColliderInfo c;
                if (f.pb != null && pbs.TryGetValue(f.pb, out p)) f.origin = OriginOf(p);
                else if (f.collider != null && cols.TryGetValue(f.collider, out c)) f.origin = OriginOf(c);
                else f.origin = OriginAvatar;
            }
        }

        private const float TinyRadius = 0.005f;
        // End bones must have about the same offset from their parent (one Endpoint Position is used for every tip).
        private const float EndpointTolerance = 0.15f;

        internal static CleanScan Build(ScanResult scan)
        {
            var result = new CleanScan();
            if (scan == null || scan.avatar == null)
                return result;
            SafetyChecks safety = SafetyChecks.For(scan);
            result.animationError = safety.animationError;

            AddUnusedColliders(scan, safety, result.findings);
            AddPhysBoneRules(scan, safety, result.findings);
            AddBrokenColliders(scan, safety, result.findings);
            AddDuplicateColliders(scan, safety, result.findings);
            AddAskRules(scan, safety, result.findings);
            AddChainRules(scan, safety, result.findings);
            AddNoMeshRule(scan, safety, result.findings);
            AddContainerFolders(scan, result.findings);

            SetOrigins(scan, result.findings);

            // What each finding saves on its own.
            int[] before = Preview(scan, null);
            foreach (CleanFinding f in result.findings)
            {
                int[] after = Preview(scan, new List<CleanFinding> { f });
                for (int i = 0; i < 4; i++)
                    f.saves[i] = before[i] - after[i];
            }
            return result;
        }

        // 1. Unused colliders.
        private static void AddUnusedColliders(ScanResult scan, SafetyChecks safety, List<CleanFinding> findings)
        {
            GameObject avatar = scan.avatar;
            foreach (ColliderInfo c in scan.colliders)
            {
                if (!c.Unused || c.component == null)
                    continue;
                findings.Add(new CleanFinding
                {
                    rule = CleanRule.UnusedCollider, key = "unused:" + c.component.GetInstanceID(), collider = c.component,
                    name = c.DisplayName, path = c.objectPath, pingTarget = c.component.gameObject,
                    action = "remove the collider" + EmptyObjectText(c.component, avatar.transform, safety),
                    blocked = safety.ColliderBlocker(c, false)
                });
            }
        }

        // Per PhysBone: 2. empty collider slots, 3. broken references, 5. empty PhysBones (in this order for each PhysBone).
        private static void AddPhysBoneRules(ScanResult scan, SafetyChecks safety, List<CleanFinding> findings)
        {
            GameObject avatar = scan.avatar;
            foreach (PhysBoneInfo p in scan.physBones)
            {
                VRCPhysBoneBase pb = p.component;
                if (pb == null)
                    continue;
                string addon = SafetyChecks.AddonBlocker(p.addonLabel, p.isAddon);
                // The same collider listed twice costs its checks twice and does nothing more.
                int repeated = 0;
                if (pb.colliders != null)
                {
                    var seen = new HashSet<VRCPhysBoneColliderBase>();
                    foreach (VRCPhysBoneColliderBase c in pb.colliders)
                        if (c != null && !seen.Add(c))
                            repeated++;
                }
                if (p.nullColliderSlots > 0 || repeated > 0)
                    findings.Add(new CleanFinding
                    {
                        rule = CleanRule.EmptySlot, key = "slots:" + pb.GetInstanceID(), pb = pb,
                        name = p.DisplayName, path = p.objectPath, pingTarget = pb.gameObject,
                        action = "remove " + (p.nullColliderSlots > 0 ? Count(p.nullColliderSlots, "empty slot", "empty slots") : "") +
                                 (p.nullColliderSlots > 0 && repeated > 0 ? " and " : "") +
                                 (repeated > 0 ? Count(repeated, "repeated entry", "repeated entries") : ""),
                        blocked = addon
                    });

                var broken = new List<string>();
                if (pb.rootTransform != null && !pb.rootTransform.IsChildOf(avatar.transform))
                    broken.Add("clear Root Transform (outside the avatar)");
                int outside = 0;
                if (pb.colliders != null)
                    foreach (VRCPhysBoneColliderBase c in pb.colliders)
                        if (c != null && !c.transform.IsChildOf(avatar.transform))
                            outside++;
                if (outside > 0)
                    broken.Add("remove " + Count(outside, "collider outside the avatar", "colliders outside the avatar"));
                int nullIgnores = 0, outsideIgnores = 0;
                if (pb.ignoreTransforms != null)
                    foreach (Transform t in pb.ignoreTransforms)
                    {
                        if (t == null) nullIgnores++;
                        else if (!t.IsChildOf(avatar.transform)) outsideIgnores++;
                    }
                if (nullIgnores > 0)
                    broken.Add("remove " + Count(nullIgnores, "empty Ignore entry", "empty Ignore entries"));
                if (outsideIgnores > 0)
                    broken.Add("remove " + Count(outsideIgnores, "Ignore entry outside the avatar", "Ignore entries outside the avatar"));
                if (broken.Count > 0)
                    findings.Add(new CleanFinding
                    {
                        rule = CleanRule.BrokenReference, key = "broken-pb:" + pb.GetInstanceID(), pb = pb,
                        name = p.DisplayName, path = p.objectPath, pingTarget = pb.gameObject,
                        action = string.Join("; ", broken.ToArray()), blocked = addon
                    });

                // 5. Empty PhysBones: the chain root alone (or nothing) and no endpoint, so no bone can swing.
                if (p.chainRoot != null && p.estTransforms <= 1 && pb.endpointPosition == Vector3.zero)
                {
                    string blocked = safety.PhysBoneBlocker(p, false);
                    if (blocked == null && !string.IsNullOrEmpty(pb.parameter))
                        blocked = ParameterBlock(safety, pb, "It sends parameters ('" + pb.parameter + "') to the animator.");
                    findings.Add(new CleanFinding
                    {
                        rule = CleanRule.EmptyPhysBone, key = "emptypb:" + pb.GetInstanceID(), pb = pb,
                        name = p.DisplayName, path = p.objectPath, pingTarget = pb.gameObject,
                        action = "remove the PhysBone" + EmptyObjectText(pb, avatar.transform, safety),
                        blocked = blocked
                    });
                }
            }
        }

        // 3. Broken references (colliders).
        private static void AddBrokenColliders(ScanResult scan, SafetyChecks safety, List<CleanFinding> findings)
        {
            GameObject avatar = scan.avatar;
            foreach (ColliderInfo c in scan.colliders)
            {
                if (c.component == null || c.component.rootTransform == null || c.component.rootTransform.IsChildOf(avatar.transform))
                    continue;
                findings.Add(new CleanFinding
                {
                    rule = CleanRule.BrokenReference, key = "broken-col:" + c.component.GetInstanceID(), collider = c.component,
                    name = c.DisplayName, path = c.objectPath, pingTarget = c.component.gameObject,
                    action = "clear Root Transform (outside the avatar)",
                    blocked = SafetyChecks.AddonBlocker(c.addonLabel, c.isAddon)
                });
            }
        }

        // 4. Duplicate colliders.
        private static void AddDuplicateColliders(ScanResult scan, SafetyChecks safety, List<CleanFinding> findings)
        {
            GameObject avatar = scan.avatar;
            var groups = new Dictionary<string, List<ColliderInfo>>();
            var order = new List<string>();
            foreach (ColliderInfo c in scan.colliders)
            {
                if (c.component == null)
                    continue;
                string k = DuplicateKey(c.component);
                List<ColliderInfo> list;
                if (!groups.TryGetValue(k, out list))
                {
                    list = new List<ColliderInfo>();
                    groups[k] = list;
                    order.Add(k);
                }
                list.Add(c);
            }
            foreach (string k in order)
            {
                List<ColliderInfo> list = groups[k];
                if (list.Count < 2)
                    continue;
                // The one that stays: a blocked one (it must stay anyway), else a used one, else the first.
                ColliderInfo keep = null;
                foreach (ColliderInfo c in list)
                    if (safety.ColliderBlocker(c, false) != null) { keep = c; break; }
                if (keep == null)
                    foreach (ColliderInfo c in list)
                        if (c.users.Count > 0) { keep = c; break; }
                if (keep == null)
                    keep = list[0];
                // The one that stays is turned on and off (toggle, animation, another tool), not only an add-on part: merging an
                // always-on duplicate into it would make that collision switch too (audit CT-CLEAN-1).
                string keepBlocker = safety.ColliderBlocker(keep, false);
                string keepSwitched = keepBlocker != null && SafetyChecks.AddonBlocker(keep.addonLabel, keep.isAddon) == null ? keepBlocker : null;
                foreach (ColliderInfo c in list)
                {
                    if (c == keep)
                        continue;
                    string blocked = safety.ColliderBlocker(c, false);
                    if (blocked == null && keepSwitched != null)
                        blocked = "The same collider '" + keep.component.name + "' is switched (" + keepSwitched.TrimEnd('.') +
                                  "); merging this one into it would switch this collision too.";
                    if (blocked == null)
                        foreach (PhysBoneInfo user in c.users)
                        {
                            string addon = SafetyChecks.AddonBlocker(user.addonLabel, user.isAddon);
                            if (addon != null) { blocked = "Used by " + user.DisplayName + ": " + addon; break; }
                        }
                    findings.Add(new CleanFinding
                    {
                        rule = CleanRule.DuplicateCollider, key = "dup:" + c.component.GetInstanceID(), collider = c.component, keep = keep.component,
                        name = c.DisplayName, path = c.objectPath, pingTarget = c.component.gameObject,
                        action = "merge into '" + keep.component.name + "'" +
                            EmptyObjectText(c.component, avatar.transform, safety),
                        blocked = blocked
                    });
                }
            }
        }

        // 6. Empty folders under the Component Tweak containers.
        private static void AddContainerFolders(ScanResult scan, List<CleanFinding> findings)
        {
            GameObject avatar = scan.avatar;
            foreach (Transform child in avatar.transform)
            {
                if (child.name != OrganizePlanner.PhysBoneRootName && child.name != OrganizePlanner.ColliderRootName)
                    continue;
                AddEmptyFolders(child, avatar.transform, findings);
            }
        }

        // ------------------------------------------------------------ Ask rules (M4a)

        private const float ReachMargin = 1.10f;

        // The sends-parameters message, plus where the animator reads them ("used by animator: <layer>") when it does.
        private static string ParameterBlock(SafetyChecks safety, VRCPhysBoneBase pb, string message)
        {
            List<string> readers = safety.ParameterReaders((pb.parameter ?? "").Trim());
            return readers.Count == 0 ? message : message + " Used by animator: " + string.Join(", ", readers.ToArray()) + ".";
        }

        // Why this PhysBone does not always run (off, object off, or something turns it on and off), or null when it always runs.
        // Only objects below the avatar root count: a spare avatar that is switched off as a whole is not "off" here.
        private static string NotAlwaysOn(SafetyChecks safety, PhysBoneInfo p, Transform avatar)
        {
            if (p == null || p.component == null)
                return "It is missing.";
            if (!p.component.enabled)
                return "It is turned off.";
            for (Transform t = p.component.transform; t != null && t != avatar; t = t.parent)
                if (!t.gameObject.activeSelf)
                    return t == p.component.transform ? "Its object is off." : "'" + t.name + "' above it is off.";
            return safety.WhatTurnsOn(p);
        }

        // Skipping an inner chain's bones in the outer PhysBone: the inner one must always run, or those bones stand still
        // whenever it is off (audit CT-CLEAN-3).
        private static string InnerOffBlocker(SafetyChecks safety, PhysBoneInfo inner, Transform avatar)
        {
            string off = NotAlwaysOn(safety, inner, avatar);
            return off == null ? null : "'" + inner.DisplayName + "' does not always run, so those bones would stand still when it is off: " + off;
        }

        private static void AddAskRules(ScanResult scan, SafetyChecks safety, List<CleanFinding> into)
        {
            Transform avatar = scan.avatar.transform;
            var pbRoots = new HashSet<Transform>();
            foreach (PhysBoneInfo p in scan.physBones)
                if (p.chainRoot != null)
                    pbRoots.Add(p.chainRoot);

            foreach (PhysBoneInfo p in scan.physBones)
            {
                VRCPhysBoneBase pb = p.component;
                if (pb == null || p.chainRoot == null)
                    continue;
                string addon = SafetyChecks.AddonBlocker(p.addonLabel, p.isAddon);
                List<Transform> chain = ChainTransforms(pb, p.chainRoot, pbRoots);

                // Parameter set, nothing reads it (never for add-on PhysBones: OSC or other tools may read it by name; never when the
                // animation read failed: the readers list is then incomplete).
                if (!string.IsNullOrEmpty(pb.parameter) && addon == null && safety.animationError == null && safety.ParameterReaders(pb.parameter.Trim()).Count == 0)
                    into.Add(new CleanFinding
                    {
                        rule = CleanRule.ParameterUnread, ask = true, key = "param:" + pb.GetInstanceID(), pb = pb,
                        name = p.DisplayName, path = p.objectPath, pingTarget = pb.gameObject,
                        action = "clear the Parameter ('" + pb.parameter + "')"
                    });

                // Is Animated not needed.
                if (pb.isAnimated)
                    into.Add(new CleanFinding
                    {
                        rule = CleanRule.IsAnimated, ask = true, key = "anim:" + pb.GetInstanceID(), pb = pb,
                        name = p.DisplayName, path = p.objectPath, pingTarget = pb.gameObject,
                        action = "turn Is Animated off",
                        blocked = addon ?? safety.AnimatedTransform(chain, avatar)
                    });

                // Dead PhysBone: off, and nothing turns it on.
                if (!p.enabled || !p.activeInHierarchy)
                {
                    string turnsOn = safety.WhatTurnsOn(p);
                    if (turnsOn == null)
                        into.Add(new CleanFinding
                        {
                            rule = CleanRule.DeadPhysBone, ask = true, key = "dead:" + pb.GetInstanceID(), pb = pb,
                            name = p.DisplayName, path = p.objectPath, pingTarget = pb.gameObject,
                            action = "remove (" + (!p.enabled ? "off" : "object off") + ", nothing turns it on)" +
                                EmptyObjectText(pb, avatar, safety),
                            blocked = addon ?? safety.PhysBoneBlocker(p, false)
                        });
                }
            }
        }

        private static void AddEmptyFolders(Transform t, Transform avatar, List<CleanFinding> into)
        {
            if (IsEmptyTree(t))
            {
                into.Add(new CleanFinding
                {
                    rule = CleanRule.EmptyFolder, key = "folder:" + t.gameObject.GetInstanceID(), folder = t.gameObject,
                    name = t.name, path = Sildar.ToggleTweak.Editor.AvatarDescriptorUtility.PathOf(t, avatar), pingTarget = t.gameObject,
                    action = t.childCount > 0 ? "remove it and its " + Count(t.childCount, "empty child", "empty children") : "remove it"
                });
                return;
            }
            foreach (Transform child in t)
                AddEmptyFolders(child, avatar, into);
        }

        // The end of a remove action: what happens to the object the component leaves (Cleaner.RemoveLeftBehind).
        // A look ahead for this component alone; the Clean report says what really happened.
        internal static string EmptyObjectText(Component c, Transform avatar, SafetyChecks safety)
        {
            if (OrganizePlanner.IsOrganized(c.transform, avatar))
                return " and its empty object";
            if (c.transform == avatar || c.transform.childCount > 0)
                return "";
            foreach (Component other in c.GetComponents<Component>())
                if (other != c && !(other is Transform))
                    return "";
            string keep = safety.EmptyObjectBlocker(c.gameObject, avatar, c);
            return keep == null ? " and its empty object" : " (its object stays: " + keep + ")";
        }

        // Only a Transform, and every child is empty too.
        internal static bool IsEmptyTree(Transform t)
        {
            if (t.GetComponents<Component>().Length != 1)
                return false;
            foreach (Transform child in t)
                if (!IsEmptyTree(child))
                    return false;
            return true;
        }

        // Same bone, shape, size, offset, Inside Bounds and Global Collision.
        private static string DuplicateKey(VRCPhysBoneColliderBase c)
        {
            Transform root = c.GetRootTransform();
            return string.Join("|", new[]
            {
                root != null ? root.GetInstanceID().ToString(CultureInfo.InvariantCulture) : "-",
                c.shapeType.ToString(), F(c.radius), F(c.height),
                F(c.position.x), F(c.position.y), F(c.position.z),
                F(c.rotation.x), F(c.rotation.y), F(c.rotation.z), F(c.rotation.w),
                c.insideBounds ? "1" : "0", c.globalCollision.ToString()
            });
        }

        private static string F(float v)
        {
            return v.ToString("R", CultureInfo.InvariantCulture);
        }

        internal static string Count(int n, string one, string many)
        {
            return n + " " + (n == 1 ? one : many);
        }

        // "1 unused collider" / "2 PhysBones that move no mesh": the rule title in the count's number. The first word goes
        // lower case unless it has another capital (PhysBone stays); the rest stays as written (Is Animated).
        internal static string RuleCount(int rule, int n)
        {
            string title = n == 1 ? RuleTitlesOne[rule] : RuleTitles[rule];
            int space = title.IndexOf(' ');
            string first = space < 0 ? title : title.Substring(0, space);
            if (first.Substring(1) == first.Substring(1).ToLowerInvariant())
                title = char.ToLowerInvariant(title[0]) + title.Substring(1);
            return n + " " + title;
        }

        // The four stats (PhysBones, transforms, colliders, checks) after the given findings (null = none),
        // with the same rules as the scan: per PhysBone, checks = checks per collider x colliders after the change.
        // A cleared Root Transform keeps its old numbers (the new chain is only known after Clean; the real stats are checked then).
        internal static int[] Preview(ScanResult scan, List<CleanFinding> ticked)
        {
            var removedPbs = new HashSet<VRCPhysBoneBase>();
            var removedCols = new HashSet<VRCPhysBoneColliderBase>();
            var mapTo = new Dictionary<VRCPhysBoneColliderBase, VRCPhysBoneColliderBase>();
            var removedFromList = new Dictionary<VRCPhysBoneBase, HashSet<VRCPhysBoneColliderBase>>();
            var fewer = new Dictionary<VRCPhysBoneBase, int>(); // transforms taken out of a chain by new ignores
            var noRepeats = new HashSet<VRCPhysBoneBase>();      // ticked "empty or repeated slots": Cleaner keeps each collider once
            if (ticked != null)
                foreach (CleanFinding f in ticked)
                {
                    if (f.rule == CleanRule.EmptySlot && f.pb != null) noRepeats.Add(f.pb);
                    if ((f.rule == CleanRule.EmptyPhysBone || f.rule == CleanRule.DeadPhysBone || f.rule == CleanRule.NoMesh || f.removePb) && f.pb != null) removedPbs.Add(f.pb);
                    if (f.alsoColliders != null)
                        foreach (VRCPhysBoneColliderBase c in f.alsoColliders)
                            if (c != null) removedCols.Add(c);
                    if (f.ignoredCount > 0 && !f.removePb && f.pb != null)
                    {
                        int n;
                        fewer.TryGetValue(f.pb, out n);
                        fewer[f.pb] = n + f.ignoredCount;
                    }
                    if ((f.rule == CleanRule.UnreachableCollider || f.rule == CleanRule.RedundantCollider) && f.pb != null && f.collider != null)
                    {
                        HashSet<VRCPhysBoneColliderBase> set;
                        if (!removedFromList.TryGetValue(f.pb, out set))
                        {
                            set = new HashSet<VRCPhysBoneColliderBase>();
                            removedFromList[f.pb] = set;
                        }
                        set.Add(f.collider);
                    }
                    if (f.rule == CleanRule.UnusedCollider && f.collider != null) removedCols.Add(f.collider);
                    if (f.rule == CleanRule.DuplicateCollider && f.collider != null && f.keep != null) mapTo[f.collider] = f.keep;
                }

            int components = 0, transforms = 0, checks = 0;
            var union = new HashSet<VRCPhysBoneColliderBase>();
            foreach (PhysBoneInfo p in scan.physBones)
            {
                if (p.component == null || removedPbs.Contains(p.component))
                    continue;
                components++;
                int lessTransforms;
                fewer.TryGetValue(p.component, out lessTransforms);
                int newTransforms = Mathf.Max(0, p.transforms - lessTransforms);
                transforms += newTransforms;
                var cols = new HashSet<VRCPhysBoneColliderBase>();
                HashSet<VRCPhysBoneColliderBase> dropped;
                removedFromList.TryGetValue(p.component, out dropped);
                foreach (ColliderInfo ci in p.colliderInfos)
                {
                    VRCPhysBoneColliderBase c = ci.component;
                    if (dropped != null && c != null && dropped.Contains(c))
                        continue;
                    VRCPhysBoneColliderBase to;
                    if (c != null && mapTo.TryGetValue(c, out to))
                        c = to;
                    if (c != null && !removedCols.Contains(c))
                        cols.Add(c);
                }
                // checks = segments x filled collider slots (a collider listed twice counts twice, like the SDK).
                // Each transform taken out of the chain takes one segment with it.
                // A merged duplicate becomes its kept collider, unless that one is already in the list: then the slot goes
                // (like Cleaner.Relink), so it is not counted twice.
                int slots = 0, newSlots = 0;
                var counted = new HashSet<VRCPhysBoneColliderBase>(); // with noRepeats: each collider once (audit CT-CLEAN-2)
                var inList = new HashSet<VRCPhysBoneColliderBase>();
                if (p.component.colliders != null)
                    foreach (VRCPhysBoneColliderBase entry in p.component.colliders)
                        if (entry != null && !mapTo.ContainsKey(entry))
                            inList.Add(entry);
                if (p.component.colliders != null)
                    foreach (VRCPhysBoneColliderBase entry in p.component.colliders)
                    {
                        if (entry == null)
                            continue;
                        slots++;
                        VRCPhysBoneColliderBase c = entry;
                        if (dropped != null && dropped.Contains(c))
                            continue;
                        VRCPhysBoneColliderBase to;
                        if (mapTo.TryGetValue(c, out to))
                        {
                            if (!inList.Add(to))
                                continue;
                            c = to;
                        }
                        if (!removedCols.Contains(c) && (!noRepeats.Contains(p.component) || counted.Add(c)))
                            newSlots++;
                    }
                if (slots > 0)
                {
                    int segments = p.checks / slots;
                    checks += Mathf.Max(0, segments - lessTransforms) * newSlots;
                }
                union.UnionWith(cols);
            }
            foreach (ColliderInfo ci in scan.colliders)
            {
                if (!ci.isGlobal || ci.component == null || removedCols.Contains(ci.component))
                    continue;
                VRCPhysBoneColliderBase to;
                union.Add(mapTo.TryGetValue(ci.component, out to) ? to : ci.component);
            }
            return new[] { components, transforms, union.Count, checks };
        }
    }
}

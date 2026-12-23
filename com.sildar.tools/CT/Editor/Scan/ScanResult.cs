using System.Collections.Generic;
using UnityEngine;
using VRC.Dynamics;
using VRC.SDKBase.Validation.Performance;

namespace Sildar.ComponentTweak.Editor
{
    // The result of one scan of an avatar. Plain C# data: it is built in one pass by AvatarScanner
    // and only read by the window. It is never saved and holds no Unity serialization.

    // One PhysBone component and its numbers.
    internal class PhysBoneInfo
    {
        public VRCPhysBoneBase component;
        public Transform chainRoot;
        public string bonePath;     // path of the chain root, relative to the avatar root
        public string objectPath;   // path of the object that holds the component

        // The numbers of the VRChat SDK for this component (the CT estimate until the SDK step fills them).
        public int transforms, colliders, checks;
        // The numbers of the Component Tweak formula, kept as a self-check.
        public int estTransforms, estColliders, estChecks;
        public int nullColliderSlots;
        public int segments;        // collision segments: one more collider slot costs this many checks

        public float radius;
        public string allowGrab, allowPose;   // "On", "Off" or "Other"
        public bool isAnimated, enabled, activeInHierarchy;

        public List<ColliderInfo> colliderInfos = new List<ColliderInfo>();
        public List<string> ttUsers = new List<string>();   // names of the Toggle Tweak toggles that touch it
        public string addonLabel;   // null, "AAO: Merge PhysBone", "add-on (MA)", ...
        public string addonName;    // add-ons: the prefab (top object under the avatar root), e.g. "marshmallow_PB_Setup"
        public bool isAddon;        // inside a VRCFury or Modular Avatar add-on: shown, never changed
        public bool addonEdit;      // inside an add-on the user edits ("Edit this add-on"): isAddon is false, addonName is kept
        public bool aaoMerged;      // listed by an AAO Merge PhysBone (kept for edited add-ons, whose addonLabel is reset)

        public string settingsKey;  // filled by the selectors later (Same settings)

        // The sort key of the tree: transforms x colliders.
        public long Cost { get { return (long)transforms * colliders; } }

        public string DisplayName { get { return chainRoot != null ? chainRoot.name : (component != null ? component.name : "?"); } }
    }

    // One collider component.
    internal class ColliderInfo
    {
        public VRCPhysBoneColliderBase component;
        public Transform rootTransform;
        public string objectPath;
        public VRCPhysBoneColliderBase.ShapeType shape;
        public float radius, height;
        public bool insideBounds;
        // Global Collision is on or "Other": VRChat counts this collider as used even when no PhysBone lists it.
        public bool isGlobal;

        public List<PhysBoneInfo> users = new List<PhysBoneInfo>();
        // The checks this collider adds: the sum over its users of (checks / colliders of that user).
        public int checksAdded;

        public List<string> ttUsers = new List<string>();
        public string addonLabel;
        public string addonName;    // add-ons: the prefab (top object under the avatar root)
        public bool isAddon;
        public bool addonEdit;      // inside an add-on the user edits: isAddon is false, addonName is kept
        // An add-on collider on a clone bone (MA Merge Armature) whose merge-target bone already holds this avatar collider.
        public ColliderInfo doubles;

        public bool Unused { get { return users.Count == 0 && !isGlobal; } }
        public bool Shared { get { return users.Count >= 2; } }

        public string DisplayName { get { return rootTransform != null ? rootTransform.name : (component != null ? component.name : "?"); } }
    }

    internal class ScanResult
    {
        public GameObject avatar;
        public List<PhysBoneInfo> physBones = new List<PhysBoneInfo>();
        // Every collider component under the avatar, used or not.
        public List<ColliderInfo> colliders = new List<ColliderInfo>();

        // Totals of the VRChat SDK (the source of truth). With sdkOk == false they are a copy of the CT estimate.
        public int sdkComponents, sdkTransforms, sdkColliders, sdkChecks;
        public PerformanceRating rankComponents, rankTransforms, rankColliders, rankChecks;
        public bool sdkOk;
        public string sdkError;
        // The next better rank and its limit per stat (components, transforms, colliders, checks). Limit -1 = unknown.
        public int[] nextLimit = { -1, -1, -1, -1 };
        public string[] nextRank = { null, null, null, null };

        // Totals of the CT formula.
        public int estComponents, estTransforms, estColliders, estChecks;

        // True when the CT formula and the SDK give the same four totals.
        public bool ParityOk
        {
            get
            {
                return estComponents == sdkComponents && estTransforms == sdkTransforms
                       && estColliders == sdkColliders && estChecks == sdkChecks;
            }
        }

        public int UnusedColliderCount
        {
            get
            {
                int n = 0;
                foreach (ColliderInfo c in colliders)
                    if (c.Unused)
                        n++;
                return n;
            }
        }

        public List<string> warnings = new List<string>();

        // Filled once by SafetyChecks.For(scan) and shared by Clean and Organize (reading the clips is slow).
        public SafetyChecks safety;
        // The Toggle Tweak data assets of this avatar (found once per scan).
        public List<ScriptableObject> ttData;

        // Scan-level notes.
        public bool aaoTrace;   // AAO Trace and Optimize with PhysBone optimizing is on this avatar
        // What each add-on merges (AddonFacts), by add-on name (top object under the avatar root).
        public Dictionary<string, AddonSummary> addons = new Dictionary<string, AddonSummary>();
        // Modular Avatar components on the avatar's own objects that make its PhysBones / colliders read only
        // ("Armature (MA Mesh Settings)"). Empty = none.
        public List<string> ownMaObjects = new List<string>();
    }
}

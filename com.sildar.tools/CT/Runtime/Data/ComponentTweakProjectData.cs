using System;
using System.Collections.Generic;
using UnityEngine;

namespace Sildar.ComponentTweak
{
    // This class must stay in a file with the same name (ComponentTweakProjectData.cs).
    // Unity links a ScriptableObject asset to its script by file name. If the names
    // differ, saved assets lose their script reference.
    [CreateAssetMenu(
        fileName = "ComponentTweakProject",
        menuName = "Sildar/Component Tweak/Project Data",
        order = 2)]
    public class ComponentTweakProjectData : ScriptableObject
    {
        // Format of the saved data. Raise it only when the meaning of saved fields changes.
        public const int CurrentDataVersion = 1;
        public int dataVersion = CurrentDataVersion;

        // Persistent identifier of the avatar root in its scene (GlobalObjectId string).
        public string avatarGlobalId = "";

        // New fields are only added at the end, so saved data keeps its meaning.

        // Organize groups (name + keywords). Empty = the default table (Hair, Body, Clothes, Accessories, Animal).
        public List<OrganizeGroup> groups = new List<OrganizeGroup>();

        // The user's own group choices, keyed by the PhysBone's bone path (the path survives Organize, the object doesn't).
        public List<OrganizePick> picks = new List<OrganizePick>();

        // What Clean did (newest first, the last 20), shown in the Settings tab (Change history). Survives restarts.
        public List<CleanReport> cleanReports = new List<CleanReport>();

        // Body map: the user's own body part for a PhysBone ("pb:" + bone path) or collider ("col:" + object path).
        // A pick always wins over the automatic rules (names do not always say what a part is).
        public List<ZonePick> zonePicks = new List<ZonePick>();

        // Add-ons the user edits like the avatar's own parts ("Edit this add-on"): Clean, Set and Body colliders may change
        // their PhysBones and colliders (on the scene instance). By add-on name = the top object under the avatar root.
        // Empty = every add-on is read only. Organize never moves add-on components.
        public List<string> editedAddons = new List<string>();

        // Add Body Colliders: the user's hand edits per body part (Edit / Lock on a part row), applied on top of each measure.
        // No entry = the measured shape.
        public List<BodyColliderEdit> bodyEdits = new List<BodyColliderEdit>();
    }

    // A body part's hand edit: moved by 'offset' along the avatar's own axes (x = its right, y = up, z = forward; metres),
    // radius x 'size', capsule length x 'height', capsule direction (0 = as measured, 1 = up-down, 2 = left-right,
    // 3 = front-back, along the avatar's axes). part = the part's code name ("Head", "BoobL").
    [Serializable]
    public class BodyColliderEdit
    {
        public string part = "";
        public Vector3 offset = Vector3.zero;
        public float size = 1f;
        public float height = 1f;
        public int direction;
    }

    // A PhysBone or collider the user put on a body part by hand.
    [Serializable]
    public class ZonePick
    {
        public string key = "";
        public string part = "";
    }

    // One Clean run: when, a one-line summary, and one line per change.
    [Serializable]
    public class CleanReport
    {
        public string date = "";
        public string summary = "";
        public List<string> lines = new List<string>();
    }

    // One Organize group. keywords: comma separated, matched inside the bone name (not case sensitive).
    [Serializable]
    public class OrganizeGroup
    {
        public string name = "";
        public string keywords = "";
    }

    // A PhysBone the user put in a group by hand.
    [Serializable]
    public class OrganizePick
    {
        public string bonePath = "";
        public string group = "";
    }
}

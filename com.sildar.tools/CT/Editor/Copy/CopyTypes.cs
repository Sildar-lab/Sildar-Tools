using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Sildar.ComponentTweak.Editor
{
    // The Copy tab's catalog: the component types that can be copied from one avatar to
    // another, in two groups. VRChat types are found by NAME, so a missing SDK type is skipped, not an error.
    internal sealed class CopyType
    {
        public string key;
        public string label;
        public string group;
        public Type type;
        // Fields that hold a size and change with the avatar scale ("Adjust scale", plan P2). Empty = nothing to adjust.
        public string[] scaleFields = new string[0];
        // "Other components": only components of exactly this type; needsConfirm = ask before it overwrites (Descriptor).
        public bool exactType;
        public bool needsConfirm;

        // The type is marked DisallowMultipleComponent: a second one cannot be added to the same object.
        public bool OnePerObject
        {
            get { return Attribute.IsDefined(type, typeof(DisallowMultipleComponent), true); }
        }
    }

    internal static class CopyTypes
    {
        internal const string GroupPhysics = "Physics";
        internal const string GroupConstraints = "Constraints";
        internal const string GroupOther = "Other";
        private const string DescriptorType = "VRC.SDK3.Avatars.Components.VRCAvatarDescriptor";
        private const string PipelineManagerType = "VRC.Core.PipelineManager";   // holds the blueprint ID: copying it would overwrite the source avatar

        private static List<CopyType> all;

        // Every type that exists in this project, physics first, then constraints.
        internal static List<CopyType> All
        {
            get
            {
                if (all == null)
                    all = Build();
                return all;
            }
        }

        internal static CopyType Find(string key)
        {
            return All.Find(t => t.key == key);
        }

        private static List<CopyType> Build()
        {
            var list = new List<CopyType>();
            const string pb = "VRC.SDK3.Dynamics.PhysBone.Components.";
            const string contact = "VRC.SDK3.Dynamics.Contact.Components.";
            const string vrcConstraint = "VRC.SDK3.Dynamics.Constraint.Components.";

            Add(list, "physbone", "PhysBones", GroupPhysics, pb + "VRCPhysBone", "radius", "endpointPosition");
            Add(list, "physbonecollider", "PhysBone Colliders", GroupPhysics, pb + "VRCPhysBoneCollider", "radius", "height");
            Add(list, "contactreceiver", "Contact Receivers", GroupPhysics, contact + "VRCContactReceiver", "radius", "height", "position");
            Add(list, "contactsender", "Contact Senders", GroupPhysics, contact + "VRCContactSender", "radius", "height", "position");

            Add(list, "aim", "Aim Constraints", GroupConstraints, "UnityEngine.Animations.AimConstraint");
            Add(list, "lookat", "LookAt Constraints", GroupConstraints, "UnityEngine.Animations.LookAtConstraint");
            Add(list, "parent", "Parent Constraints", GroupConstraints, "UnityEngine.Animations.ParentConstraint");
            Add(list, "position", "Position Constraints", GroupConstraints, "UnityEngine.Animations.PositionConstraint");
            Add(list, "rotation", "Rotation Constraints", GroupConstraints, "UnityEngine.Animations.RotationConstraint");
            Add(list, "scale", "Scale Constraints", GroupConstraints, "UnityEngine.Animations.ScaleConstraint");

            Add(list, "vrcaim", "VRCAimConstraint", GroupConstraints, vrcConstraint + "VRCAimConstraint");
            Add(list, "vrclookat", "VRCLookAtConstraint", GroupConstraints, vrcConstraint + "VRCLookAtConstraint");
            Add(list, "vrcparent", "VRCParentConstraint", GroupConstraints, vrcConstraint + "VRCParentConstraint");
            Add(list, "vrcposition", "VRCPositionConstraint", GroupConstraints, vrcConstraint + "VRCPositionConstraint");
            Add(list, "vrcrotation", "VRCRotationConstraint", GroupConstraints, vrcConstraint + "VRCRotationConstraint");
            Add(list, "vrcscale", "VRCScaleConstraint", GroupConstraints, vrcConstraint + "VRCScaleConstraint");
            return list;
        }

        // ------------------------------------------------------------------- other components (P2)

        // The script types on the source that are not in the catalog: one entry per distinct type (exact match), friendly label
        // for the known ones. Components inside add-ons are not counted (they travel with the add-on). PipelineManager is left out.
        internal static List<CopyType> BuildOthers(GameObject source)
        {
            var list = new List<CopyType>();
            if (source == null)
                return list;
            Transform root = source.transform;
            SafetyChecks safety = SafetyChecks.For(source);
            var seen = new HashSet<Type>();
            foreach (MonoBehaviour mb in source.GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (mb == null)
                    continue;
                Type t = mb.GetType();
                if (seen.Contains(t) || t.FullName == PipelineManagerType || All.Any(c => c.type == t))
                    continue;
                if (mb.transform != root && InsideAddon(mb.transform, root, safety))
                    continue;
                seen.Add(t);
                list.Add(new CopyType
                {
                    key = "other:" + t.FullName,
                    label = LabelOf(t),
                    group = GroupOther,
                    type = t,
                    exactType = true,
                    needsConfirm = t.FullName == DescriptorType
                });
            }
            list.Sort((a, b) => string.Compare(a.label, b.label, StringComparison.OrdinalIgnoreCase));
            return list;
        }

        // True when the object is, or sits below, an add-on of the source: a prefab instance root below the avatar (its own
        // object counts, the prefab travels as a whole) or a Modular Avatar / VRCFury add-on root ABOVE it (the object that
        // holds the MA / VRCFury component itself does not count, so those components can be copied).
        internal static bool InsideAddon(Transform t, Transform root, SafetyChecks safety)
        {
            for (Transform p = t; p != null && p != root; p = p.parent)
                if (AddonPrefabs.IsAddonRoot(p, root) || AddonUnpacked.IsRoot(p, root))
                    return true;
            return t != root && safety.AddonAbove(t.parent, root) != null;
        }

        // The components of one object that belong to the type: exactly its type for "Other", the type and subclasses for the catalog.
        internal static Component[] ComponentsOn(Transform t, CopyType type)
        {
            Component[] all = t.GetComponents(type.type);
            return type.exactType ? all.Where(c => c != null && c.GetType() == type.type).ToArray() : all;
        }

        private static string LabelOf(Type t)
        {
            string name = t.Name;
            string ns = t.Namespace ?? "";
            if (t.FullName == DescriptorType)
                return "VRC Avatar Descriptor";
            if (ns.StartsWith("nadena.dev.modular_avatar", StringComparison.Ordinal))
                return "Modular Avatar: " + Nicify(name.StartsWith("ModularAvatar", StringComparison.Ordinal) ? name.Substring(13) : name);
            if (ns == "VF.Model" && name == "VRCFury")
                return "VRCFury";
            if (ns.StartsWith("VF.", StringComparison.Ordinal))
                return "VRCFury: " + Nicify(name);
            if (ns.StartsWith("Anatawa12.AvatarOptimizer", StringComparison.Ordinal) || ns.StartsWith("Anolis.AvatarOptimizer", StringComparison.Ordinal))
                return "Avatar Optimizer: " + Nicify(name);
            return Nicify(name);
        }

        private static string Nicify(string s)
        {
            return string.IsNullOrEmpty(s) ? s : ObjectNames.NicifyVariableName(s);
        }

        private static void Add(List<CopyType> list, string key, string label, string group, string typeName, params string[] scaleFields)
        {
            Type t = FindType(typeName);
            if (t == null || !typeof(Component).IsAssignableFrom(t))
                return;
            list.Add(new CopyType { key = key, label = label, group = group, type = t, scaleFields = scaleFields });
        }

        private static Type FindType(string fullName)
        {
            foreach (System.Reflection.Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = a.GetType(fullName, false);
                if (t != null)
                    return t;
            }
            return null;
        }
    }
}

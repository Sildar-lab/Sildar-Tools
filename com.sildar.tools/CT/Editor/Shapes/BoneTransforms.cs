using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Sildar.ComponentTweak.Editor
{
    // One bone of the Shapes tab's Transform view: its local values now, the values of its prefab (the reference), and the Modular Avatar
    // Scale Adjuster scale when it has one. `changed` = something differs from the reference (or the bone has a Scale Adjuster).
    internal sealed class BoneEntry
    {
        public string path;             // below the avatar root
        public Transform bone;
        public string group;            // body region, CopyTransforms.Groups
        public bool hasRef;             // false: no prefab to compare with
        public Vector3 pos, scale, refPos, refScale;
        public Quaternion rot = Quaternion.identity, refRot = Quaternion.identity;
        public bool hasMa;              // a Modular Avatar Scale Adjuster sits on the bone
        public Vector3 maScale = Vector3.one;
        public bool posChanged, rotChanged, scaleChanged;

        public bool MaChanged { get { return hasMa && (maScale - Vector3.one).sqrMagnitude > BoneTransforms.Eps * BoneTransforms.Eps; } }
        public bool Changed { get { return posChanged || rotChanged || scaleChanged || hasMa; } }
    }

    // Shapes tab, Transform view engine: which bones of the avatar's armature differ from the avatar prefab (or carry a Modular Avatar
    // Scale Adjuster), the Scale Adjuster read / write (by type name and the field m_Scale, no Modular Avatar reference), and Reset to
    // prefab in one Undo step. No UI here.
    internal static class BoneTransforms
    {
        internal const float Eps = 1e-4f;
        internal const string ScaleAdjusterType = "ModularAvatarScaleAdjuster";

        // The bone the values are compared with. Tests replace it; the default is the same bone in the original prefab / model.
        internal static Func<Transform, Transform> ReferenceOf = t => PrefabUtility.GetCorrespondingObjectFromOriginalSource(t);

        // The avatar's armature root: the parent of the humanoid Hips (the Hips itself when it sits directly under the avatar root);
        // without a humanoid rig, the child named "Armature". Null when none.
        internal static Transform ArmatureRoot(GameObject avatar)
        {
            if (avatar == null)
                return null;
            var animator = avatar.GetComponent<Animator>();
            if (animator != null && animator.isHuman)
            {
                Transform hips = animator.GetBoneTransform(HumanBodyBones.Hips);
                if (hips != null)
                    return hips.parent != null && hips.parent != avatar.transform ? hips.parent : hips;
            }
            return CopyTransforms.UniqueChild(avatar.transform, "Armature");
        }

        // The Scale Adjuster component of a bone, or null.
        internal static Component FindScaleAdjuster(Transform t)
        {
            foreach (Component c in t.GetComponents<Component>())
                if (c != null && c.GetType().Name == ScaleAdjusterType)
                    return c;
            return null;
        }

        internal static bool TryGetMaScale(Transform t, out Vector3 scale)
        {
            scale = Vector3.one;
            Component c = FindScaleAdjuster(t);
            if (c == null)
                return false;
            SerializedProperty p = new SerializedObject(c).FindProperty("m_Scale");
            if (p == null || p.propertyType != SerializedPropertyType.Vector3)
                return false;
            scale = p.vector3Value;
            return true;
        }

        // Writes the Scale Adjuster's scale (Undo-recorded by ApplyModifiedProperties). False when the bone has none.
        internal static bool SetMaScale(Transform t, Vector3 scale)
        {
            Component c = FindScaleAdjuster(t);
            if (c == null)
                return false;
            var so = new SerializedObject(c);
            SerializedProperty p = so.FindProperty("m_Scale");
            if (p == null || p.propertyType != SerializedPropertyType.Vector3)
                return false;
            p.vector3Value = scale;
            so.ApplyModifiedProperties();
            return true;
        }

        // The bones of the avatar's armature, in hierarchy order: the changed ones, or every bone when allBones. Add-on objects
        // (outfits, Modular Avatar / VRCFury parts) and everything below them are left out.
        internal static List<BoneEntry> List(GameObject avatar, bool allBones)
        {
            var list = new List<BoneEntry>();
            Transform root = ArmatureRoot(avatar);
            if (root == null)
                return list;
            SafetyChecks safety = SafetyChecks.For(avatar);
            Dictionary<Transform, string> regions = CopyTransforms.HumanoidRegions(avatar);
            Collect(root, avatar, safety, regions, allBones, list);
            return list;
        }

        private static void Collect(Transform t, GameObject avatar, SafetyChecks safety, Dictionary<Transform, string> regions, bool allBones,
            List<BoneEntry> list)
        {
            if (t != avatar.transform && CopyTransforms.IsAddon(t, avatar.transform, safety))
                return;
            BoneEntry e = Read(t, avatar, regions);
            if (allBones || e.Changed)
                list.Add(e);
            for (int i = 0; i < t.childCount; i++)
                Collect(t.GetChild(i), avatar, safety, regions, allBones, list);
        }

        internal static BoneEntry Read(Transform t, GameObject avatar, Dictionary<Transform, string> regions)
        {
            var e = new BoneEntry
            {
                path = Sildar.ToggleTweak.Editor.AvatarDescriptorUtility.PathOf(t, avatar),
                bone = t,
                pos = t.localPosition,
                rot = t.localRotation,
                scale = t.localScale,
                group = CopyTransforms.RegionOf(t, avatar.transform, regions)
            };
            Transform r = ReferenceOf != null ? ReferenceOf(t) : null;
            if (r != null && r != t)
            {
                e.hasRef = true;
                e.refPos = r.localPosition;
                e.refRot = r.localRotation;
                e.refScale = r.localScale;
                e.posChanged = (e.pos - e.refPos).sqrMagnitude > Eps * Eps;
                e.rotChanged = Quaternion.Angle(e.rot, e.refRot) > 0.01f;
                e.scaleChanged = (e.scale - e.refScale).sqrMagnitude > Eps * Eps;
            }
            e.hasMa = TryGetMaScale(t, out e.maScale);
            return e;
        }

        // Puts the given bones back to their reference values (and a Scale Adjuster back to 1) in one Undo step. Returns how many bones
        // changed. Bones without a reference only get their Scale Adjuster reset.
        internal static int Reset(List<BoneEntry> entries)
        {
            if (entries == null || entries.Count == 0)
                return 0;
            Undo.IncrementCurrentGroup();   // a slider edit of the same frame stays its own step
            Undo.SetCurrentGroupName("Reset bones to prefab");
            int group = Undo.GetCurrentGroup();
            int count = 0;
            foreach (BoneEntry e in entries)
            {
                if (e == null || e.bone == null)
                    continue;
                bool done = false;
                if (e.hasRef && (e.posChanged || e.rotChanged || e.scaleChanged))
                {
                    Undo.RecordObject(e.bone, "Reset bones to prefab");
                    e.bone.localPosition = e.refPos;
                    e.bone.localRotation = e.refRot;
                    e.bone.localScale = e.refScale;
                    EditorUtility.SetDirty(e.bone);
                    PrefabUtility.RecordPrefabInstancePropertyModifications(e.bone);
                    done = true;
                }
                if (e.MaChanged && SetMaScale(e.bone, Vector3.one))
                    done = true;
                if (done)
                    count++;
            }
            Undo.CollapseUndoOperations(group);
            return count;
        }
    }
}

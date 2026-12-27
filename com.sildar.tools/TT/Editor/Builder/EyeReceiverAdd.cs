using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Sildar.ToggleTweak.Editor
{
    // Eyes setup (Reactions): adds a VRC Contact Receiver for a reaction the avatar has none for, placed like Sildar's own setup
    // on the test avatar: a child of a "Contacts" object at the avatar root, rootTransform = Head (headpat capsule on top of the head) or
    // LeftEye / RightEye (a small sphere just in front of the eye), Proximity (a Float), Self + Others, not Local Only.
    // Sizes and offsets are scaled by the avatar's eye distance and turned into the bone's own axes, so a rotated or scaled
    // bone still gets the receiver in the same place. One Undo. The VRChat Dynamics component is written by type name and
    // SerializedObject (like EyeReactionFind), so a project without it compiles and Add refuses.
    internal static class EyeReceiverAdd
    {
        internal sealed class Result
        {
            public bool ok;
            public string error = "";
            public string path = "";
            public string parameter = "";
            public Component component;
        }

        // The test avatar's eye distance in meters: the table below is measured on it.
        internal const float ReferenceEyeDistance = 0.0555f;
        internal const string ContactsObject = "Contacts";

        // One receiver as on the test avatar (Head and eye bones there have no rotation and scale 1, the avatar faces +Z), in avatar axes.
        private sealed class Place
        {
            public string objectName;
            public string parameter;
            public HumanBodyBones bone;
            public int shape; // SDK ShapeType: 0 Sphere, 1 Capsule
            public float radius;
            public float height;
            public Vector3 position;
            public Vector3 rotation;
            public string tag;
        }

        private static Place PlaceOf(EyeReactionPart part)
        {
            switch (part)
            {
                case EyeReactionPart.Headpat:
                    return new Place { objectName = "HeadPat", parameter = "Contacts/HeadPat", bone = HumanBodyBones.Head, shape = 1, radius = 0.034f, height = 0.11f, position = new Vector3(0f, 0.1f, 0.03f), rotation = new Vector3(0f, 0f, 270f), tag = "Hand" };
                case EyeReactionPart.PokeLeft:
                    return new Place { objectName = "EyePokeLeft", parameter = "Contacts/EyePokeL", bone = HumanBodyBones.LeftEye, shape = 0, radius = 0.01f, position = new Vector3(0.004f, -0.001f, 0.035f), tag = "Finger" };
                case EyeReactionPart.PokeRight:
                    return new Place { objectName = "EyePokeRight", parameter = "Contacts/EyePokeR", bone = HumanBodyBones.RightEye, shape = 0, radius = 0.01f, position = new Vector3(-0.004f, -0.001f, 0.035f), tag = "Finger" };
                default:
                    return null;
            }
        }

        // Null when Add would go ahead (nothing is changed by asking).
        internal static string Refusal(GameObject avatar, EyeReactionPart part)
        {
            if (avatar == null)
                return "Select the avatar first.";
            Place place = PlaceOf(part);
            if (place == null)
                return "Only headpat and eye pokes get a receiver here.";
            if (ReceiverType() == null)
                return "VRChat Dynamics (contact receivers) is not in this project.";
            if (BoneOf(avatar, HumanBodyBones.Head) == null)
                return "The avatar has no Head bone (Humanoid rig or a bone named Head).";
            if (BoneOf(avatar, place.bone) == null)
                return "The avatar has no " + (place.bone == HumanBodyBones.LeftEye ? "left" : "right") + " eye bone (Humanoid rig or a bone named " + (place.bone == HumanBodyBones.LeftEye ? "Eye_L" : "Eye_R") + ").";
            Transform contacts = avatar.transform.Find(ContactsObject);
            if (contacts != null && contacts.Find(place.objectName) != null)
                return "An object " + ContactsObject + "/" + place.objectName + " is already on the avatar.";
            if (HasReceiverWithParameter(avatar, place.parameter))
                return "A receiver with the parameter " + place.parameter + " is already on the avatar.";
            return null;
        }

        internal static Result Add(GameObject avatar, EyeReactionPart part)
        {
            var result = new Result();
            string refusal = Refusal(avatar, part);
            if (refusal != null)
            {
                result.error = refusal;
                return result;
            }
            Place place = PlaceOf(part);
            Transform bone = BoneOf(avatar, place.bone);
            float scale = EyeScale(avatar);
            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            Transform contacts = avatar.transform.Find(ContactsObject);
            if (contacts == null)
            {
                var made = new GameObject(ContactsObject);
                Undo.RegisterCreatedObjectUndo(made, "Add receiver " + place.objectName);
                made.transform.SetParent(avatar.transform, false);
                contacts = made.transform;
            }
            var go = new GameObject(place.objectName);
            Undo.RegisterCreatedObjectUndo(go, "Add receiver " + place.objectName);
            go.transform.SetParent(contacts, false);
            Component component = Undo.AddComponent(go, ReceiverType());

            // Avatar axes -> the bone's own axes (rotation and scale), sizes in the bone's scale.
            Quaternion avatarRotation = avatar.transform.rotation;
            Vector3 localPosition = bone.InverseTransformVector(avatarRotation * (place.position * scale));
            Quaternion localRotation = Quaternion.Inverse(bone.rotation) * avatarRotation * Quaternion.Euler(place.rotation);
            float boneScale = MaxAbs(bone.lossyScale);
            if (boneScale < 1e-6f)
                boneScale = 1f;
            using (var so = new SerializedObject(component))
            {
                SetObject(so, "rootTransform", bone);
                SetEnum(so, "shapeType", place.shape);
                SetFloat(so, "radius", place.radius * scale / boneScale);
                if (place.shape == 1)
                    SetFloat(so, "height", place.height * scale / boneScale);
                SetVector3(so, "position", localPosition);
                SetQuaternion(so, "rotation", localRotation);
                SetString(so, "parameter", place.parameter);
                SetEnum(so, "receiverType", 2); // Proximity: a Float
                SetBool(so, "allowSelf", true);
                SetBool(so, "allowOthers", true);
                SetBool(so, "localOnly", false);
                SerializedProperty tags = so.FindProperty("collisionTags");
                if (tags != null && tags.isArray)
                {
                    tags.arraySize = 1;
                    tags.GetArrayElementAtIndex(0).stringValue = place.tag;
                }
                so.ApplyModifiedProperties();
            }
            EditorUtility.SetDirty(go);
            Undo.CollapseUndoOperations(group);
            PrefabUtility.RecordPrefabInstancePropertyModifications(component);
            result.ok = true;
            result.component = component;
            result.parameter = place.parameter;
            result.path = AvatarDescriptorUtility.PathOf(go.transform, avatar);
            return result;
        }

        // The avatar's eye distance over the test avatar's; 1 when an eye is missing or both sit on one point.
        internal static float EyeScale(GameObject avatar)
        {
            Transform left = BoneOf(avatar, HumanBodyBones.LeftEye);
            Transform right = BoneOf(avatar, HumanBodyBones.RightEye);
            if (left == null || right == null)
                return 1f;
            float distance = Vector3.Distance(left.position, right.position);
            return distance < 0.001f ? 1f : distance / ReferenceEyeDistance;
        }

        private static bool HasReceiverWithParameter(GameObject avatar, string parameter)
        {
            foreach (Component c in avatar.GetComponentsInChildren<Component>(true))
            {
                if (c == null || c.GetType().Name != "VRCContactReceiver")
                    continue;
                using (var so = new SerializedObject(c))
                {
                    SerializedProperty p = so.FindProperty("parameter");
                    if (p != null && p.propertyType == SerializedPropertyType.String && p.stringValue == parameter)
                        return true;
                }
            }
            return false;
        }

        private static Type ReceiverType()
        {
            return AppDomain.CurrentDomain.GetAssemblies()
                .SelectMany(a => { try { return a.GetTypes(); } catch { return new Type[0]; } })
                .FirstOrDefault(t => t.Name == "VRCContactReceiver" && typeof(Component).IsAssignableFrom(t));
        }

        // Humanoid bone first; no Humanoid rig (a test avatar): the bone named Head, Eye_L / LeftEye, Eye_R / RightEye.
        internal static Transform BoneOf(GameObject avatar, HumanBodyBones bone)
        {
            Animator animator = avatar.GetComponent<Animator>();
            if (animator != null && animator.isHuman)
                return animator.GetBoneTransform(bone);
            string[] names = bone == HumanBodyBones.Head ? new[] { "head" }
                : bone == HumanBodyBones.LeftEye ? new[] { "eyel", "lefteye" }
                : new[] { "eyer", "righteye" };
            return avatar.GetComponentsInChildren<Transform>(true)
                .FirstOrDefault(t => names.Contains(new string(t.name.Where(char.IsLetter).ToArray()).ToLowerInvariant()));
        }

        private static float MaxAbs(Vector3 v)
        {
            return Mathf.Max(Mathf.Abs(v.x), Mathf.Max(Mathf.Abs(v.y), Mathf.Abs(v.z)));
        }

        private static void SetString(SerializedObject so, string field, string value)
        {
            SerializedProperty p = so.FindProperty(field);
            if (p != null)
                p.stringValue = value;
        }

        private static void SetBool(SerializedObject so, string field, bool value)
        {
            SerializedProperty p = so.FindProperty(field);
            if (p != null)
                p.boolValue = value;
        }

        private static void SetFloat(SerializedObject so, string field, float value)
        {
            SerializedProperty p = so.FindProperty(field);
            if (p != null)
                p.floatValue = value;
        }

        private static void SetVector3(SerializedObject so, string field, Vector3 value)
        {
            SerializedProperty p = so.FindProperty(field);
            if (p != null && p.propertyType == SerializedPropertyType.Vector3)
                p.vector3Value = value;
        }

        private static void SetQuaternion(SerializedObject so, string field, Quaternion value)
        {
            SerializedProperty p = so.FindProperty(field);
            if (p != null && p.propertyType == SerializedPropertyType.Quaternion)
                p.quaternionValue = value;
        }

        private static void SetObject(SerializedObject so, string field, UnityEngine.Object value)
        {
            SerializedProperty p = so.FindProperty(field);
            if (p != null && p.propertyType == SerializedPropertyType.ObjectReference)
                p.objectReferenceValue = value;
        }

        private static void SetEnum(SerializedObject so, string field, int index)
        {
            SerializedProperty p = so.FindProperty(field);
            if (p == null)
                return;
            if (p.propertyType == SerializedPropertyType.Enum)
                p.enumValueIndex = index;
            else
                p.intValue = index;
        }
    }
}

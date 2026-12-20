using UnityEditor.Animations;
using UnityEngine;
using VRC.SDK3.Avatars.Components;

namespace Sildar.ToggleTweak.Editor
{
    // Avatar lookup shared by TT and CT: the Detect Avatar button (DetectAvatar), the avatar root of a selection
    // (FindAvatarRoot), the VRCAvatarDescriptor, the avatars in the open scenes and the FX controller (GetFxController).
    internal static class AvatarDescriptorUtility
    {
        // The Detect Avatar button of both windows:
        // 1. The avatar (or a child of it) that is selected in the Hierarchy.
        // 2. If nothing useful is selected: the active avatars in the open scenes. One is used; several: a menu to pick one.
        // setStatus gets the window's status text; noAvatarText is the text when the scenes have no avatar at all.
        internal static void DetectAvatar(System.Action<GameObject> setAvatar, System.Action<string> setStatus, string noAvatarText)
        {
            GameObject detected = FindAvatarRoot(UnityEditor.Selection.activeGameObject);
            if (detected != null)
            {
                setAvatar(detected);
                return;
            }

            var active = new System.Collections.Generic.List<GameObject>();
            bool anyAvatar = false;
            foreach (VRCAvatarDescriptor descriptor in SceneAvatars())
            {
                anyAvatar = true;
                if (descriptor.gameObject.activeInHierarchy)
                    active.Add(descriptor.gameObject);
            }

            if (active.Count == 1)
            {
                setAvatar(active[0]);
                return;
            }
            if (active.Count > 1)
            {
                var menu = new UnityEditor.GenericMenu();
                foreach (GameObject avatar in active)
                {
                    GameObject captured = avatar;
                    menu.AddItem(new GUIContent(captured.name), false, () => setAvatar(captured));
                }
                setStatus("Several avatars are active. Pick one in the menu.");
                menu.ShowAsContext();
                return;
            }
            setStatus(anyAvatar
                ? "No active avatar found. Turn on the avatar or select it in the Hierarchy, then click Detect Avatar."
                : noAvatarText);
        }

        // True when the object lives in an open scene (not a prefab file in the Project window). The avatar fields of TT and
        // CT refuse anything else, so no button ever edits a prefab file in place (CT audit SET-1).
        public static bool IsSceneObject(GameObject go)
        {
            return go != null && !UnityEditor.EditorUtility.IsPersistent(go) && go.scene.IsValid();
        }

        // Walks up from the selected object and returns the first object that has a
        // VRCAvatarDescriptor. It does not search child objects, so the result is
        // always the real avatar root or null.
        public static GameObject FindAvatarRoot(GameObject selected)
        {
            if (selected == null)
                return null;

            Transform current = selected.transform;
            while (current != null)
            {
                if (current.GetComponent<VRCAvatarDescriptor>() != null)
                    return current.gameObject;

                current = current.parent;
            }

            return null;
        }

        // Every avatar in the open scenes (inactive ones too). The ONE list all tools use: no assets, no hidden objects,
        // no copies in the NDMF / Modular Avatar preview scene ("___...").
        public static System.Collections.Generic.List<VRCAvatarDescriptor> SceneAvatars()
        {
            var list = new System.Collections.Generic.List<VRCAvatarDescriptor>();
            foreach (VRCAvatarDescriptor d in Object.FindObjectsOfType<VRCAvatarDescriptor>(true))
            {
                if (d == null)
                    continue;
                GameObject go = d.gameObject;
                if (!go.scene.IsValid() || UnityEditor.EditorUtility.IsPersistent(go) || (go.hideFlags & HideFlags.HideInHierarchy) != 0)
                    continue;
                if (go.scene.name.StartsWith("___", System.StringComparison.Ordinal))
                    continue;
                list.Add(d);
            }
            return list;
        }

        public static VRCAvatarDescriptor GetDescriptor(GameObject candidate)
        {
            return candidate != null ? candidate.GetComponent<VRCAvatarDescriptor>() : null;
        }

        // The FX Animator Controller of the descriptor, or null (also null when the FX layer holds another kind of controller).
        // customOnly: a layer that uses the default VRChat controller is ignored.
        public static AnimatorController GetFxController(VRCAvatarDescriptor descriptor, bool customOnly)
        {
            if (descriptor == null || descriptor.baseAnimationLayers == null)
                return null;
            foreach (VRCAvatarDescriptor.CustomAnimLayer layer in descriptor.baseAnimationLayers)
                if (layer.type == VRCAvatarDescriptor.AnimLayerType.FX && !(customOnly && layer.isDefault))
                    return layer.animatorController as AnimatorController;
            return null;
        }

        public static AnimatorController GetFxController(GameObject avatar, bool customOnly)
        {
            return GetFxController(GetDescriptor(avatar), customOnly);
        }

        // The descriptor of the prefab the avatar comes from (nearest first) whose FX is not a TT_ copy, or null.
        // After Duplicate the avatar uses clean TT_ copies; the creator's prefab still points at the original FX, Parameters and menu.
        public static VRCAvatarDescriptor PrefabSourceDescriptor(GameObject avatar, System.Func<UnityEngine.Object, bool> isTtCopy)
        {
            VRCAvatarDescriptor d = GetDescriptor(avatar);
            if (d == null || !UnityEditor.PrefabUtility.IsPartOfPrefabInstance(d))
                return null;
            for (VRCAvatarDescriptor src = UnityEditor.PrefabUtility.GetCorrespondingObjectFromSource(d);
                 src != null && src != d;
                 src = UnityEditor.PrefabUtility.GetCorrespondingObjectFromSource(src))
            {
                AnimatorController fx = GetFxController(src, false);
                if (fx != null && !isTtCopy(fx))
                    return src;
            }
            return null;
        }

        public static bool HasDescriptor(GameObject candidate)
        {
            return GetDescriptor(candidate) != null;
        }

        // Hierarchy path of t below root ("Armature/Hips/Skirt"), shared by TT and CT. The root itself gives "";
        // a t that is not below root (or a null root) gives the path from its scene root. A null t gives "".
        internal static string PathOf(Transform t, Transform root)
        {
            return t == null ? "" : UnityEditor.AnimationUtility.CalculateTransformPath(t, root);
        }

        // PathOf below the avatar's root; "" when t or the avatar is null.
        internal static string PathOf(Transform t, GameObject avatar)
        {
            return t == null || avatar == null ? "" : PathOf(t, avatar.transform);
        }
    }
}

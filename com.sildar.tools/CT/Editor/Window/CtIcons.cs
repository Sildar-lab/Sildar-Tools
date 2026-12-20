using Sildar.ToggleTweak.Editor;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sildar.ComponentTweak.Editor
{
    // The type icons of CT rows: a bone for PhysBones and Unity's green sphere for colliders (both come from Core TypeIcons;
    // the bone is the Lucide 'bone' icon, ISC license), and the icon of a Copy tab type.
    internal static class CtIcons
    {
        internal static VisualElement MakeBone(float size = 14f) => TypeIcons.Bone(size);

        internal static VisualElement MakeCollider(float size = 14f) => TypeIcons.Collider(size);

        // The icon of a Copy tab type (14 px), or null when none fits: the row then keeps an empty slot of the same width.
        // PhysBone = the bone, PhysBone Collider = the sphere. VRC constraints use the icon of the Unity constraint they mirror.
        // Components with their own Unity icon use it (the generic script icon does not count). VRChat contacts use a Lucide crosshair / zap (Core TypeIcons). VRCFury: none.
        internal const float CopyIconSize = 14f;

        internal static VisualElement ForCopyType(CopyType t)
        {
            if (t == null || t.type == null)
                return null;
            string name = t.type.Name;
            if (name == "VRCPhysBone")
                return MakeBone(CopyIconSize);
            if (name == "VRCPhysBoneCollider")
                return MakeCollider(CopyIconSize);
            if (name == "VRCContactReceiver")
                return TypeIcons.ContactReceiver(CopyIconSize);
            if (name == "VRCContactSender")
                return TypeIcons.ContactSender(CopyIconSize);
            Texture image = null;
            if (name.StartsWith("VRC") && name.EndsWith("Constraint"))
                image = BuiltIn(name.Substring(3));
            else if (name == "VRCAvatarDescriptor")
                image = BuiltIn("Avatar");
            else if (name == "VRCSpatialAudioSource")
                image = BuiltIn("AudioSource");
            else
            {
                image = EditorGUIUtility.ObjectContent(null, t.type).image;
                if (image != null && image.name.Contains("Script Icon"))
                    image = null;
            }
            if (image == null)
                return null;
            var icon = new Image { image = image, scaleMode = ScaleMode.ScaleToFit, pickingMode = PickingMode.Ignore };
            icon.style.width = CopyIconSize;
            icon.style.height = CopyIconSize;
            icon.style.flexShrink = 0;
            return icon;
        }

        private static Texture BuiltIn(string unityTypeName) => TypeIcons.BuiltIn(unityTypeName);

        internal static VisualElement Make(bool colliders, float size = 14f)
            => colliders ? MakeCollider(size) : MakeBone(size);
    }
}

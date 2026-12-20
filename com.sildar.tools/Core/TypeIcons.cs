using System;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sildar.ToggleTweak.Editor
{
    // The type icon of a row that names an object (14 px, a fixed slot so the names line up): Unity's built-in icon of the
    // type, or a Lucide icon where Unity has none (the bone). No icon = an empty slot of the same width (STYLE.md "Icons").
    internal static class TypeIcons
    {
        internal const float Size = 14f;
        // Slot width = icon + the gap to the name.
        internal const float Gap = 4f;
        internal const float SlotWidth = Size + Gap;

        // Pale bone on the dark window; a darker bone on the light window (the pale one nearly vanishes there).
        private static Color BoneColor() => EditorGUIUtility.isProSkin ? new Color(0.90f, 0.87f, 0.80f) : new Color(0.55f, 0.48f, 0.36f);

        // The Lucide bone (PhysBone), stroked.
        internal static VisualElement Bone(float size = Size) => LucideIcons.Make("bone", size, BoneColor);

        // VRChat contacts (Unity has no icon for them): a Lucide crosshair for a receiver (it takes a touch), a Lucide zap for
        // a sender (it gives one), in the same pale colour as the bone.
        internal static VisualElement ContactReceiver(float size = Size) => LucideIcons.Make("crosshair", size, BoneColor);

        internal static VisualElement ContactSender(float size = Size) => LucideIcons.Make("zap", size, BoneColor);

        // Unity's SphereCollider icon (green). A green dot when the icon is missing.
        internal static VisualElement Collider(float size = Size)
        {
            Texture image = BuiltIn("SphereCollider");
            VisualElement icon;
            if (image != null)
                icon = new Image { image = image, scaleMode = ScaleMode.ScaleToFit };
            else
            {
                icon = new VisualElement();
                icon.style.backgroundColor = ToggleTweakStyle.Green;
                float r = size / 2f;
                icon.style.borderTopLeftRadius = r;
                icon.style.borderTopRightRadius = r;
                icon.style.borderBottomLeftRadius = r;
                icon.style.borderBottomRightRadius = r;
            }
            return Fixed(icon, size);
        }

        // The Unity icon of a type (not the generic script icon), or null.
        internal static VisualElement ForType(Type type, float size = Size)
        {
            if (type == null)
                return null;
            Texture image = EditorGUIUtility.ObjectContent(null, type).image;
            if (image == null || image.name.Contains("Script Icon"))
                return null;
            return Fixed(new Image { image = image, scaleMode = ScaleMode.ScaleToFit }, size);
        }

        // A kind name: "bone", "collider", "mesh", "material", "texture", "folder". Unknown kind = null (empty slot).
        internal static VisualElement ForKind(string kind, float size = Size)
        {
            switch (kind)
            {
                case "bone": return Bone(size);
                case "collider": return Collider(size);
                case "mesh": return ForType(typeof(Mesh), size);
                case "material": return ForType(typeof(Material), size);
                case "texture": return ForType(typeof(Texture2D), size);
                case "folder":
                    Texture folder = BuiltIn("Folder");
                    return folder == null ? null : Fixed(new Image { image = folder, scaleMode = ScaleMode.ScaleToFit }, size);
                default: return null;
            }
        }

        // The fixed-width slot a row puts before its name: the icon, or nothing in the same width.
        internal static VisualElement Slot(VisualElement icon)
        {
            var slot = new VisualElement { name = "tt-type-icon-slot", pickingMode = PickingMode.Ignore };
            slot.style.width = SlotWidth;
            slot.style.minWidth = SlotWidth;
            slot.style.flexShrink = 0;
            slot.style.flexDirection = FlexDirection.Row;
            slot.style.alignItems = Align.Center;
            if (icon != null)
                slot.Add(icon);
            return slot;
        }

        internal static Texture BuiltIn(string unityTypeName)
        {
            GUIContent content = EditorGUIUtility.IconContent(ToggleTweakUi.Icon("d_" + unityTypeName + " Icon"));
            if (content == null || content.image == null)
                content = EditorGUIUtility.IconContent(unityTypeName + " Icon");
            return content != null ? content.image : null;
        }

        private static VisualElement Fixed(VisualElement icon, float size)
        {
            icon.pickingMode = PickingMode.Ignore;
            icon.style.width = size;
            icon.style.height = size;
            icon.style.flexShrink = 0;
            return icon;
        }
    }
}

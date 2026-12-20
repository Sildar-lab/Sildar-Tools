using System;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sildar.ToggleTweak.Editor
{
    // Menus tab: the "Icons" button at the right end of the search bar opens the Icon batch window (Make missing, Remake
    // all). The window puts each icon in its field through SetBatchIcon, the same edit as a pick or a drop (Undo, Apply flag).
    public partial class ToggleTweakWindow
    {
        private VisualElement WithIconBatchButton(VisualElement filterBar)
        {
            Button icons = ToggleTweakUi.MakeSmallButton("", "Icon batch: make the missing icons, or remake the ones the Icon Maker made.", OpenIconBatch, 2f);
            StyleCameraButton(icons, 6f);
            icons.name = "tt-icon-batch";
            icons.SetEnabled(avatarRoot != null && projectData != null);
            filterBar[0].Add(icons);
            return filterBar;
        }

        // Both camera buttons (the batch one in the search bar, the one at each icon field) look alike: a square 18 x 18
        // button like the "+" next to it, the icon centered, and a fixed gap on its left.
        private const float CameraButtonSize = 18f;
        private const float CameraGapLeft = 3f;   // gap before the camera at an icon field
        private const float CameraGapRight = 4f;
        private const float IconFieldMinWidth = 40f;
        // The least width of an icon field row: the field at its smallest, plus the camera with its two gaps.
        private const float IconFieldRowMinWidth = IconFieldMinWidth + CameraGapLeft + CameraButtonSize + CameraGapRight;

        private static void StyleCameraButton(Button camera, float marginLeft)
        {
            ToggleTweakUi.SetLucideButtonIcon(camera, "camera", "d_Camera Icon");
            camera.style.width = CameraButtonSize;
            camera.style.minWidth = CameraButtonSize;
            camera.style.height = CameraButtonSize;
            camera.style.minHeight = CameraButtonSize;
            camera.style.flexShrink = 0;
            camera.style.marginLeft = marginLeft;
        }

        private void OpenIconBatch()
        {
            if (avatarRoot == null || projectData == null) return;
            IconBatchWindow.Open(projectData, avatarRoot, SetBatchIcon, RebuildListAfterPicker);
        }

        // Puts a texture in one item's icon field with Undo, as the field's own pick does.
        private void SetBatchIcon(IconBatchItem item, Texture2D icon)
        {
            IconTarget t = item.Target;
            if (item.Group != null)
            {
                Undo.RecordObject(projectData, "Toggle Tweak: Change Menu Icon");
                item.Group.icon = icon;
                MarkGroupNeedsApply(item.Group);
                MarkDirty();
            }
            else if (item.Preset != null)
                EditToggle(item.Preset, "Toggle Tweak: Change Preset Icon", () => item.Preset.icon = icon, false);
            else if (t.Option != null)
                EditToggle(t.Toggle, "Toggle Tweak: Change Option Icon", () => t.Option.icon = icon, false);
            else if (t.Toggle != null)
                EditToggle(t.Toggle, "Toggle Tweak: Change Toggle Icon", () => t.Toggle.icon = icon, false);
        }
    }
}

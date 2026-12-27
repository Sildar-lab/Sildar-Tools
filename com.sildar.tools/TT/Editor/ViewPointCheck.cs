using System.Globalization;
using UnityEngine;
using VRC.SDK3.Avatars.Components;

namespace Sildar.ToggleTweak.Editor
{
    // The view point of the VRC Avatar Descriptor against the height of the eye bones, for the Check tab. The view point is in metres
    // and does not follow the avatar's scale, so scaling an avatar leaves it too low or too high. Read only.
    internal static class ViewPointCheck
    {
        // The difference that counts as wrong, as a part of the eye height: 5 cm on an avatar with its eyes at 1.25 m.
        internal const float MaxPart = 0.04f;

        // The Check line, or null when the height is fine or the avatar has no two eye bones.
        internal static string Problem(VRCAvatarDescriptor descriptor)
        {
            if (descriptor == null)
                return null;
            Transform left = EyeReceiverAdd.BoneOf(descriptor.gameObject, HumanBodyBones.LeftEye);
            Transform right = EyeReceiverAdd.BoneOf(descriptor.gameObject, HumanBodyBones.RightEye);
            if (left == null || right == null)
                return null;
            Transform root = descriptor.transform;
            float eyes = Vector3.Dot((left.position + right.position) / 2f - root.position, root.up);
            return HeightProblem(descriptor.ViewPosition.y, eyes);
        }

        // Only the height: how far the view point sits in front of the eyes is the creator's choice.
        internal static string HeightProblem(float view, float eyes)
        {
            float off = view - eyes;
            // Eyes at or under the feet: not a real rig (an eye mesh with its origin at the root).
            if (eyes <= 0f || Mathf.Abs(off) <= eyes * MaxPart)
                return null;
            return "The view point is " + (Mathf.Abs(off) * 100f).ToString("0.#", CultureInfo.InvariantCulture) + " cm " + (off < 0f ? "below" : "above") +
                   " the eyes. In the VRC Avatar Descriptor, set View Position Y to about " + eyes.ToString("0.00", CultureInfo.InvariantCulture) + " (now " +
                   view.ToString("0.00", CultureInfo.InvariantCulture) + ").";
        }
    }
}

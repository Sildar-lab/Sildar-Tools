using UnityEngine;

namespace Sildar.ToggleTweak.Editor
{
    // The Animation tab is built in ToggleTweakWindowAnimationTree.cs. This file keeps the helper that opens a clip.
    public partial class ToggleTweakWindow
    {
        // Opens Unity's Animation window with this clip on the avatar, so scrubbing moves the avatar (AnimationWindowBridge.cs: a
        // temporary in-memory controller sits on the avatar's Animator until the next tab change, save or Play mode).
        // It does not edit, record or save the clip.
        private void OpenClipInAnimationWindow(AnimationClip clip)
        {
            AnimationWindowBridge.Open(avatarRoot, clip);
        }
    }
}

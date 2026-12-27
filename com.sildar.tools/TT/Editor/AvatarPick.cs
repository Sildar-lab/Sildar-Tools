using System;
using UnityEditor;
using UnityEngine;

namespace Sildar.ToggleTweak.Editor
{
    // A Toggle Tweak or Component Tweak window: what it shows now, for a window that opens (AvatarPick.Shown).
    internal interface IAvatarWindow
    {
        GameObject ShownAvatar { get; }
    }

    // Both windows on the same avatar: a pick by hand in one is passed to the other (Component Tweak can reference Toggle Tweak, not the
    // other way round, so this lives here). The window that follows only looks and never passes it on.
    internal static class AvatarPick
    {
        // Who changed something (a window or its Setup section), and the avatar picked there; null: only the Setup section changed.
        internal static event Action<object, GameObject> Changed;

        // A field for the tests: they can not enter Play mode.
        internal static Func<bool> playing = () => EditorApplication.isPlaying || EditorApplication.isPlayingOrWillChangePlaymode;

        // A pick by hand. An empty one is not passed on, and nothing is in Play mode (the avatar there is a copy).
        internal static void Pick(object sender, GameObject avatar)
        {
            if (avatar != null && !playing())
                Changed?.Invoke(sender, avatar);
        }

        // Something else in the Setup section changed: the other window draws its section again.
        internal static void Redraw(object sender)
        {
            Changed?.Invoke(sender, null);
        }

        // The avatar another open window shows, or null.
        internal static GameObject Shown(object opening)
        {
            if (Changed == null || playing())
                return null;
            foreach (Delegate follower in Changed.GetInvocationList())
                if (follower.Target != opening && follower.Target is IAvatarWindow window && window.ShownAvatar != null)
                    return window.ShownAvatar;
            return null;
        }

        // Package tests: the user's open windows neither follow the test windows nor give them their avatar. Returns the way back.
        internal static Action Mute()
        {
            Action<object, GameObject> open = Changed;
            Changed = null;
            return () => Changed = open;
        }
    }
}

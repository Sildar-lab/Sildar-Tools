using System.Collections.Generic;
using Sildar.ToggleTweak.Editor;

namespace Sildar.ComponentTweak.Editor
{
    // Recent actions of this Unity session (shown in the Settings log). The storage is Toggle Tweak's ActionLogStore with
    // Component Tweak's own key, so the two Consoles never mix.
    internal static class ActionLog
    {
        private static readonly ActionLogStore Store = new ActionLogStore("ComponentTweak.ActionLog");
        internal static void Add(string action, string result, ActionLevel level) { Store.Add(action, result, level); }
        internal static List<ActionLogEntry> Read() { return Store.Read(); }
    }
}

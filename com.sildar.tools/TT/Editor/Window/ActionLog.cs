using System.Collections.Generic;

namespace Sildar.ToggleTweak.Editor
{
    // The action log of the Console tab (recent actions: Ok / Warning / Error), TT's own key in the shared ActionLogStore (Core).
    internal static class ActionLog
    {
        private static readonly ActionLogStore Store = new ActionLogStore("ToggleTweak.ActionLog");
        internal static void Add(string action, string result, ActionLevel level) { Store.Add(action, result, level); }
        internal static List<ActionLogEntry> Read() { return Store.Read(); }
    }
}

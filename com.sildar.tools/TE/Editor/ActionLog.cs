using System.Collections.Generic;
using Sildar.ToggleTweak.Editor;

namespace Sildar.TextureExtractor
{
    // The action log of the Log tab (recent actions: Ok / Warning / Error). The store, level and entry are Core's
    // ActionLogStore (this tool's own SessionState key).

    internal static class ActionLog
    {
        private static readonly ActionLogStore Store = new ActionLogStore("TextureExtractor.ActionLog");
        internal static void Add(string action, string result, ActionLevel level) { Store.Add(action, result, level); }
        internal static List<ActionLogEntry> Read() { return Store.Read(); }
        internal static void Clear() { Store.Clear(); }
    }
}

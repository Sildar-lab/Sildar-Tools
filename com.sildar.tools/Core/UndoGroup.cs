using System;
using UnityEditor;
using UnityEngine;

namespace Sildar.ToggleTweak.Editor
{
    // The start and the failure text of every "one Undo step" action in Toggle Tweak and Component Tweak.
    internal static class UndoGroup
    {
        // The one sentence every confirm text, tooltip and message uses to say Ctrl+Z undoes the action.
        internal const string Sentence = "Ctrl+Z undoes it.";

        // Starts a named Undo group and returns its id (for Undo.CollapseUndoOperations). own = false: no new group, the
        // records join the caller's group (Apply All, Apply Menu); the id is still the current one.
        internal static int Begin(string name, bool own = true)
        {
            if (own)
            {
                Undo.IncrementCurrentGroup();
                Undo.SetCurrentGroupName(name);
            }
            return Undo.GetCurrentGroup();
        }

        // Logs the exception and returns "<what> failed: <message>" plus the hint that Edit > Undo reverts the partial change.
        internal static string Failed(string what, Exception exception)
        {
            Debug.LogException(exception);
            return what + " failed: " + exception.Message + "\nSome assets may have been partly changed. Use Edit > Undo to revert.";
        }

        // The partial change was already undone (full-review TT-5): "<what> failed: <message>" plus "nothing was changed".
        internal static string FailedReverted(string what, Exception exception)
        {
            Debug.LogException(exception);
            return what + " failed: " + exception.Message + "\nNothing was changed: the partial change was undone.";
        }
    }
}

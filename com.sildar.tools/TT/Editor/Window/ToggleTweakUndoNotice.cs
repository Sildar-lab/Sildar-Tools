using UnityEditor;
using UnityEngine;

namespace Sildar.ToggleTweak.Editor
{
    // Shows a short message when Ctrl+Z (Undo) or Ctrl+Y (Redo) undoes or redoes a Toggle Tweak action:
    // a notice inside the open Toggle Tweak window, and a line in the Unity Console.
    // Only actions whose Undo name contains "Toggle Tweak" are shown.
    [InitializeOnLoad]
    internal static class ToggleTweakUndoNotice
    {
        private const string Marker = "Toggle Tweak";

        static ToggleTweakUndoNotice()
        {
            Undo.undoRedoEvent -= OnUndoRedo;
            Undo.undoRedoEvent += OnUndoRedo;
        }

        private static void OnUndoRedo(in UndoRedoInfo info)
        {
            string name = info.undoName;
            if (string.IsNullOrEmpty(name) || name.IndexOf(Marker, System.StringComparison.Ordinal) < 0)
                return;

            string message = (info.isRedo ? "Redo: " : "Undo: ") + name;
            Debug.Log("Toggle Tweak - " + message);
            ActionLog.Add(info.isRedo ? "Redo" : "Undo", name, ActionLevel.Ok);

            foreach (ToggleTweakWindow window in Resources.FindObjectsOfTypeAll<ToggleTweakWindow>())
                if (window != null)
                    window.ShowNotification(new GUIContent(message), 4.0);
        }
    }
}

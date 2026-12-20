using Sildar.ToggleTweak.Editor;
using UnityEditor;
using UnityEngine;

namespace Sildar.ComponentTweak.Editor
{
    // Shows a short message when Ctrl+Z (Undo) or Ctrl+Y (Redo) undoes or redoes a Component Tweak action:
    // a notice inside the open Component Tweak window and a Recent actions line (no Unity Console line).
    // Only actions whose Undo name contains "Component Tweak" are shown.
    [InitializeOnLoad]
    internal static class ComponentTweakUndoNotice
    {
        private const string Marker = "Component Tweak";

        static ComponentTweakUndoNotice()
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
            ActionLog.Add(info.isRedo ? "Redo" : "Undo", name, ActionLevel.Ok);

            foreach (ComponentTweakWindow window in Resources.FindObjectsOfTypeAll<ComponentTweakWindow>())
                if (window != null)
                    window.ShowNotification(new GUIContent(message), 4.0);
        }
    }
}

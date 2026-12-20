using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sildar.ToggleTweak.Editor
{
    // The Clean up window (opened from the Settings tab). The cleaning content itself is in ToggleTweakWindowClean.cs.
    public partial class ToggleTweakWindow
    {
        private TrashWindow trashWindow;
        private ToggleTweakProjectData trashProject;

        // The "Clean up" button of the Tools section in Settings: opens the Clean up window.
        private Button BuildTrashButton()
        {
            Button button = MakeSmallButton(null,
                "Open the Clean up window: move unused files, parameters and layers to the Trash folder.", OpenTrashWindow);
            ToggleTweakUi.Row(button);
            button.style.justifyContent = Justify.Center;
            Texture trashIcon = TrashIconTexture();
            if (trashIcon != null)
            {
                var icon = new Image { image = trashIcon };
                ToggleTweakUi.Size(icon, 16, 16);
                icon.style.marginRight = 4;
                icon.pickingMode = PickingMode.Ignore;
                button.Add(icon);
            }
            var buttonLabel = new Label("Clean up");
            buttonLabel.pickingMode = PickingMode.Ignore;
            button.Add(buttonLabel);
            return button;
        }

        internal static Texture TrashIconTexture()
        {
            GUIContent content = EditorGUIUtility.IconContent(ToggleTweakUi.Icon("d_TreeEditor.Trash"));
            if (content == null || content.image == null)
                content = EditorGUIUtility.IconContent("TreeEditor.Trash");
            if (content == null || content.image == null)
                content = EditorGUIUtility.IconContent("d_TreeEditor.Trash");
            return content != null ? content.image : null;
        }

        internal void OpenTrashWindow()
        {
            if (trashWindow == null)
            {
                trashProject = projectData;
                trashWindow = TrashWindow.Open(this);
                return;
            }
            trashWindow.Focus();
            trashWindow.Rebuild();
        }

        internal void TrashWindowClosed(TrashWindow window)
        {
            if (trashWindow == window)
                trashWindow = null;
        }

        // After a script reload the open Clean up window links itself again (its OnDisable cut the link).
        // False when another Clean up window is already linked: that window then closes.
        internal bool TrashWindowReloaded(TrashWindow window)
        {
            if (trashWindow != null && trashWindow != window)
                return false;
            trashWindow = window;
            if (trashProject == null)
                trashProject = projectData;
            return true;
        }

        // The content of the Clean up window. Without a project there is nothing to clean: a message is shown.
        internal VisualElement BuildTrashContent()
        {
            if (projectData == null)
            {
                return MakeEmptyState("Select Avatar Data in the Settings tab first.");
            }
            return BuildCleanTab();
        }

        // Called when the window content is built: the Clean up window follows the project.
        private void SyncTrashWindow()
        {
            if (trashWindow == null)
                return;
            if (trashProject != projectData)
            {
                // Another project: the old scan does not fit any more.
                cleanScan = null;
                cleanMessage = "";
                trashChecked.Clear();
                trashProject = projectData;
            }
            trashWindow.Rebuild();
        }

        // The Clean up window is built again after the current event (the click that caused it is still running).
        private void RefreshCleanView()
        {
            if (trashWindow == null)
                return;
            TrashWindow window = trashWindow;
            window.rootVisualElement.schedule.Execute(() =>
            {
                if (window != null)
                    window.Rebuild();
            });
        }
    }
}

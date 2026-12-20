using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sildar.ToggleTweak.Editor
{
    // The "Import Menu" window. It is a utility window like Color Radial, opened with the "Import Menu..." button
    // of the Settings tab. It shows the content that the Toggle Tweak window builds (the drop zone, the list
    // and the Import button). The scan and the import are done by the Toggle Tweak window, so nothing else changed.
    internal class ImportMenuWindow : EditorWindow
    {
        // Serialized so the link survives a script reload (the window then stays open and links itself again).
        [SerializeField] private ToggleTweakWindow owner;

        internal static ImportMenuWindow Open(ToggleTweakWindow owner)
        {
            var window = CreateInstance<ImportMenuWindow>();
            window.owner = owner;
            window.titleContent = new GUIContent("Import Menu");
            window.minSize = new Vector2(560f, 380f);
            Rect parent = owner.position;
            window.position = new Rect(parent.x + 30f, parent.y + 50f, Mathf.Clamp(parent.width, 600f, 760f), 640f);
            window.ShowUtility();
            window.Rebuild();
            return window;
        }

        private void OnEnable()
        {
            // After a script reload: close when the Toggle Tweak window is gone (or has another such window open),
            // else link to it again and build the empty content again (the reload keeps the owner but empties the root).
            EditorApplication.delayCall += () =>
            {
                if (this == null)
                    return;
                if (owner == null || !owner.ImportWindowReloaded(this))
                    Close();
                else if (rootVisualElement.childCount == 0)
                    Rebuild();
            };
        }

        private void OnDisable()
        {
            if (owner != null)
                owner.ImportWindowClosed(this);
        }

        internal void Rebuild()
        {
            if (owner == null)
                return;
            VisualElement root = rootVisualElement;
            root.Clear();
            root.style.paddingLeft = 6;
            root.style.paddingRight = 6;
            root.style.paddingTop = 6;
            root.style.paddingBottom = 6;
            root.Add(owner.BuildImportTab());
        }
    }
}

using UnityEngine;
using UnityEngine.UIElements;

namespace Sildar.ToggleTweak.Editor
{
    // The "Clean up" window. It is a utility window like the Import Menu window, opened with the "Clean up" button
    // of the Settings tab. It shows the content that the Toggle Tweak window builds (scan, list, Clean selected).
    // The scan and the cleaning are done by the Toggle Tweak window, so nothing else changed.
    internal class TrashWindow : UnityEditor.EditorWindow
    {
        // Serialized so the link survives a script reload (the window then stays open and links itself again).
        [SerializeField] private ToggleTweakWindow owner;

        internal static TrashWindow Open(ToggleTweakWindow owner)
        {
            var window = CreateInstance<TrashWindow>();
            window.owner = owner;
            window.titleContent = new GUIContent("Clean up", ToggleTweakWindow.TrashIconTexture());
            window.minSize = new Vector2(420f, 320f);
            Rect parent = owner.position;
            window.position = new Rect(parent.x + 30f, parent.y + 50f, Mathf.Clamp(parent.width, 520f, 700f), 560f);
            window.ShowUtility();
            window.Focus();
            window.Rebuild();
            return window;
        }

        private void OnEnable()
        {
            // After a script reload: close when the Toggle Tweak window is gone (or has another such window open),
            // else link to it again and build the empty content again (the reload keeps the owner but empties the root).
            UnityEditor.EditorApplication.delayCall += () =>
            {
                if (this == null)
                    return;
                if (owner == null || !owner.TrashWindowReloaded(this))
                    Close();
                else if (rootVisualElement.childCount == 0)
                    Rebuild();
            };
        }

        private void OnDisable()
        {
            if (owner != null)
                owner.TrashWindowClosed(this);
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
            root.Add(owner.BuildTrashContent());
        }
    }
}

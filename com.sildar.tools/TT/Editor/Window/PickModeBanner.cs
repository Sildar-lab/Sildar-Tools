using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sildar.ToggleTweak.Editor
{
    // Eyedropper pick mode: a small window that stays open while the user changes a property in the Material inspector.
    // Every editor update it asks the MaterialChangeWatcher what changed, restores the material and calls the picker's
    // onPick with the matching entry. It ends after the pick (once the material has been quiet for a few frames), on
    // Cancel, when the host window closes and after a script reload.
    internal class PickModeBanner : EditorWindow
    {
        private const int QuietFramesToEnd = 10;
        private static readonly Vector2 BannerSize = new Vector2(420f, 96f);

        private MaterialChangeWatcher watcher;
        private List<Material> materials;
        private List<PickerItem> items;
        private bool forRenderer;
        private Action<PickerItem> onPick;
        private Func<bool> hostAlive;
        private UnityEngine.Object oldSelection;
        private Label note;
        private string lastNote;
        private bool picked;
        private bool ended;
        private int quietFrames;
        private int baselineGroup;

        // Starts pick mode for the materials. forRenderer: the list uses the animated (renamed) names of the renderer.
        public static void Start(List<PickerItem> items, bool forRenderer, IEnumerable<Material> watch,
            Action<PickerItem> onPick, Func<bool> hostAlive)
        {
            foreach (PickModeBanner old in Resources.FindObjectsOfTypeAll<PickModeBanner>())
                old.Close();
            List<Material> list = (watch ?? Enumerable.Empty<Material>()).Where(m => m != null).Distinct().ToList();
            if (list.Count == 0)
                return;
            PickModeBanner banner = CreateInstance<PickModeBanner>();
            banner.titleContent = new GUIContent("Eyedropper");
            banner.items = items;
            banner.forRenderer = forRenderer;
            banner.onPick = onPick;
            banner.hostAlive = hostAlive;
            banner.materials = list;
            banner.watcher = new MaterialChangeWatcher(list);
            banner.oldSelection = Selection.activeObject;
            Rect main = EditorGUIUtility.GetMainWindowPosition();
            banner.minSize = BannerSize;
            banner.maxSize = new Vector2(BannerSize.x, 400f);
            banner.ShowUtility();
            banner.position = new Rect(main.xMax - BannerSize.x - 40f, main.y + 90f, BannerSize.x, BannerSize.y);
            if (list.Count == 1)
                Selection.activeObject = list[0];
            banner.Build();
            banner.baselineGroup = Undo.GetCurrentGroup();
            EditorApplication.update += banner.Tick;
        }

        private void OnEnable()
        {
            // After a script reload nothing is kept: the window closes at once.
            if (watcher == null)
                EditorApplication.delayCall += () =>
                {
                    if (this != null && watcher == null)
                        Close();
                };
        }

        private void OnDisable()
        {
            EditorApplication.update -= Tick;
            Finish();
        }

        private void Build()
        {
            VisualElement root = rootVisualElement;
            ToggleTweakUi.Margin(root, 6f);
            root.Add(ToggleTweakUi.MakeLabel("Change a property in the Material inspector", null, FontStyle.Bold, true));
            note = ToggleTweakUi.MakeLabel("", null, FontStyle.Normal, true, marginTop: 2f);
            note.tooltip = "A Poiyomi lock or unlock you do here stays after Cancel.";
            root.Add(note);
            var bar = new VisualElement();
            bar.style.flexDirection = FlexDirection.Row;
            bar.style.marginTop = 4f;
            if (materials.Count > 1)
            {
                var dropdown = new DropdownField(materials.Select(m => m.name).ToList(), -1)
                {
                    tooltip = "Show this material in the Inspector."
                };
                dropdown.label = "";
                dropdown.SetValueWithoutNotify("Select material");
                ToggleTweakUi.Flex(dropdown, 1f, 1f);
                dropdown.RegisterValueChangedCallback(evt =>
                {
                    int index = dropdown.index;
                    if (index >= 0 && index < materials.Count && materials[index] != null)
                        Selection.activeObject = materials[index];
                });
                bar.Add(dropdown);
            }
            else
                bar.Add(new VisualElement { style = { flexGrow = 1 } });
            bar.Add(ToggleTweakUi.MakeSmallButton("Cancel", "Stop picking and leave the materials as they are.", () => End(), 6f));
            root.Add(bar);
        }

        private void Tick()
        {
            if (ended || watcher == null)
                return;
            if (hostAlive == null || !hostAlive() || EditorApplication.isCompiling)
            {
                End();
                return;
            }
            if (!picked)
                ShowNote(LockedMaterial() != null
                    ? "Unlock the material first: the inspector is read-only while it is locked."
                    : "Drag a slider, type a value or click Animated / Renamed.");
            MaterialChange change;
            if (!watcher.Poll(out change))
            {
                // Quiet frame: the Undo group a user change will land in starts here.
                baselineGroup = Undo.GetCurrentGroup();
                if (picked && ++quietFrames >= QuietFramesToEnd)
                    End();
                return;
            }
            quietFrames = 0;
            if (picked)
            {
                // A slider drag goes on writing: keep putting it back, without a new Undo step each frame.
                watcher.Restore(change.material, false);
                return;
            }
            PickerItem item = PickFromChange.Find(items, change, forRenderer);
            // The restore and the user's change become one Undo step, so Ctrl+Z / Ctrl+Y never leave the material changed.
            watcher.Restore(change.material);
            Undo.CollapseUndoOperations(baselineGroup);
            if (item == null)
            {
                ShowNote("'" + change.property + "' is not in the list. Change another property.");
                return;
            }
            picked = true;
            ShowNote("Picked " + item.display);
            onPick(item);
        }

        private Material LockedMaterial()
        {
            foreach (Material material in materials)
            {
                IShaderAdapter adapter = ShaderAdapters.For(material);
                if (material != null && adapter != null && adapter.IsLocked(material))
                    return material;
            }
            return null;
        }

        private void ShowNote(string text)
        {
            if (note == null || text == lastNote)
                return;
            lastNote = text;
            note.text = text;
        }

        // Ends pick mode. A change made since the last frame, before the user pressed Cancel, is put back too.
        private void End()
        {
            if (ended)
                return;
            MaterialChange change;
            if (watcher != null && !picked && watcher.Poll(out change))
                watcher.Restore(change.material);
            Close();
        }

        private void Finish()
        {
            if (ended)
                return;
            ended = true;
            if (watcher != null)
                Selection.activeObject = oldSelection;
        }
    }
}

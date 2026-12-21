using System;
using UnityEditor;
using UnityEngine.UIElements;

namespace Sildar.ComponentTweak.Editor
{
    // Keeps the open tab up to date (Avatar, Clean, Colliders). Changes in the Hierarchy or in the Inspector start a rescan
    // after a short pause, so dragging objects around does not make the window lag. Material / texture / shader edits do not
    // rescan; changes on the Copy source avatar only redraw the Copy tab.
    public partial class ComponentTweakWindow
    {
        // Pause after the last change before the rescan runs (ms).
        private const long RescanDelayMs = 300;

        // The one scheduled rescan. Every new change pushes it back, so it runs once, 300 ms after the last change.
        [NonSerialized] private IVisualElementScheduledItem rescanItem;
        // The same for a Copy tab refresh after a change on the source avatar.
        [NonSerialized] private IVisualElementScheduledItem copyRefreshItem;
        // Changes came while the Avatar tab was closed: scan when it opens again.
        [NonSerialized] private bool scanDirty;
        // A change came in Play mode: the numbers are from before.
        [NonSerialized] private bool scanPaused;

        private void HookScanEvents()
        {
            // Remove first so the handlers can never be added twice.
            UnhookScanEvents();
            // (No hierarchyChanged hook: it fires for every change in every scene. ObjectChangeEvents below says what changed.)
            // Every undoable change in the Hierarchy or the Inspector; OnObjectChangesForScan keeps only those on the avatar.
            ObjectChangeEvents.changesPublished += OnObjectChangesForScan;
            // The collider helper draws in the Scene view.
            SceneView.duringSceneGui += OnHelperSceneGui;
            EditorApplication.playModeStateChanged += OnPlayModeChangedForScan;
        }

        private void UnhookScanEvents()
        {
            ObjectChangeEvents.changesPublished -= OnObjectChangesForScan;
            SceneView.duringSceneGui -= OnHelperSceneGui;
            EditorApplication.playModeStateChanged -= OnPlayModeChangedForScan;
        }

        // Leaving Play mode reloads the scene, so the last scan points at objects that are gone: the tabs kept "Paused in Play
        // mode", a greyed Back to bones, and Clean said "Nothing to clean" until the Rescan button (audit C1). Scan again.
        internal void OnPlayModeChangedForScan(PlayModeStateChange state)
        {
            if (state != PlayModeStateChange.EnteredEditMode)
                return;
            scanDirty = true;
            ScheduleRescan();
        }

        // Only changes that can touch this avatar start a rescan: scene objects under the avatar root, and asset edits
        // (clips, controllers, Toggle Tweak data). Edits to other objects in the scene are ignored. Changes under the Copy
        // source avatar only refresh the Copy tab (no scan: the scan is of this avatar).
        private void OnObjectChangesForScan(ref ObjectChangeEventStream stream)
        {
            bool source = false;
            for (int i = 0; i < stream.length; i++)
            {
                if (ChangeTouchesAvatar(ref stream, i))
                {
                    if (EditorApplication.timeSinceStartup - undoStamp < 1.0)
                        ClearResultLines();
                    // A rename in the Hierarchy: the bar shows the new name now, also on a tab that does not rescan.
                    UpdateActionBar();
                    // The scan redraws the Copy tab too (RunScan -> RefreshCopy).
                    ScheduleRescan();
                    // A deleted or added object changes the Shapes list; a property change (slider) does not.
                    for (int k = i; k < stream.length; k++)
                    {
                        ObjectChangeKind kind = stream.GetEventType(k);
                        if (kind == ObjectChangeKind.DestroyGameObjectHierarchy || kind == ObjectChangeKind.ChangeGameObjectStructure
                            || kind == ObjectChangeKind.ChangeGameObjectStructureHierarchy)
                        {
                            ScheduleShapesRefresh();
                            break;
                        }
                    }
                    return;
                }
                // ReferenceEquals: a source deleted just now is Unity-null but still set; its delete event must redraw the tab.
                if (!source && !ReferenceEquals(copySource, null) && ChangeTouchesRoot(ref stream, i, copySource, false))
                    source = true;
                if (!source && ChangeTouchesWorkAvatar(ref stream, i))
                    source = true;
            }
            if (source)
                ScheduleCopyRefresh();
        }

        // True when the change sits under the Copy tab's own avatar (when that is not the Settings avatar, whose changes rescan).
        internal bool ChangeTouchesWorkAvatar(ref ObjectChangeEventStream stream, int i)
        {
            return !ReferenceEquals(workAvatar, null) && workAvatar != avatarRoot && ChangeTouchesRoot(ref stream, i, workAvatar, false);
        }

        private bool ChangeTouchesAvatar(ref ObjectChangeEventStream stream, int i)
        {
            return ChangeTouchesRoot(ref stream, i, avatarRoot, true);
        }

        // True when the change sits under root. assets: asset edits and other events count too (the avatar scan reads clips,
        // controllers and the CT data); the Copy source reads only its scene objects.
        internal bool ChangeTouchesRoot(ref ObjectChangeEventStream stream, int i, UnityEngine.GameObject root, bool assets)
        {
            switch (stream.GetEventType(i))
            {
                case ObjectChangeKind.ChangeGameObjectOrComponentProperties:
                {
                    stream.GetChangeGameObjectOrComponentPropertiesEvent(i, out var e);
                    return IsUnder(e.instanceId, root);
                }
                case ObjectChangeKind.ChangeGameObjectStructure:
                {
                    stream.GetChangeGameObjectStructureEvent(i, out var e);
                    return IsUnder(e.instanceId, root);
                }
                case ObjectChangeKind.ChangeGameObjectStructureHierarchy:
                {
                    stream.GetChangeGameObjectStructureHierarchyEvent(i, out var e);
                    return IsUnder(e.instanceId, root);
                }
                case ObjectChangeKind.ChangeGameObjectParent:
                {
                    stream.GetChangeGameObjectParentEvent(i, out var e);
                    return IsUnder(e.instanceId, root) || IsUnder(e.previousParentInstanceId, root) || IsUnder(e.newParentInstanceId, root);
                }
                case ObjectChangeKind.CreateGameObjectHierarchy:
                {
                    stream.GetCreateGameObjectHierarchyEvent(i, out var e);
                    return IsUnder(e.instanceId, root);
                }
                case ObjectChangeKind.DestroyGameObjectHierarchy:
                {
                    stream.GetDestroyGameObjectHierarchyEvent(i, out var e);
                    // The object is gone: its old parent tells where it was (no parent = a root object, maybe the avatar).
                    // A deleted avatar or source is Unity-null here, so this case does not test root.
                    return e.parentInstanceId == 0 || IsUnder(e.parentInstanceId, root);
                }
                case ObjectChangeKind.ChangeAssetObjectProperties:
                {
                    if (!assets)
                        return false;
                    // The Edit mode sliders write the CT data on every tick: no rescan for that, or the panel (and the slider being
                    // dragged) is rebuilt mid-drag (audit COL-5). A material, texture or shader can not change the scan either.
                    stream.GetChangeAssetObjectPropertiesEvent(i, out var e);
                    if (bodyEditParts.Count > 0 && projectData != null && e.instanceId == projectData.GetInstanceID())
                        return false;
                    return AssetEditRescans(EditorUtility.InstanceIDToObject(e.instanceId));
                }
                case ObjectChangeKind.UpdatePrefabInstances:
                {
                    // A prefab revert / apply: the avatar rescans as before; the Copy source only when an updated instance is under it.
                    if (assets)
                        return true;
                    stream.GetUpdatePrefabInstancesEvent(i, out var e);
                    foreach (int id in e.instanceIds)
                        if (IsUnder(id, root))
                            return true;
                    return false;
                }
                default:
                    // Scene open/close, asset create/destroy, ...: rescan.
                    return assets;
            }
        }

        // An edited asset that can change the scan: false for a material, texture or shader (a slider on a material sends one
        // event per tick, R2 CT6); true for everything else, and for an asset that can not be found (unknown = rescan).
        internal static bool AssetEditRescans(UnityEngine.Object asset)
        {
            return !(asset is UnityEngine.Material || asset is UnityEngine.Texture || asset is UnityEngine.Shader);
        }

        private static bool IsUnder(int instanceId, UnityEngine.GameObject root)
        {
            if (root == null)
                return false;
            UnityEngine.Object o = EditorUtility.InstanceIDToObject(instanceId);
            var go = o as UnityEngine.GameObject;
            if (go == null && o is UnityEngine.Component c)
                go = c.gameObject;
            return go != null && go.transform.IsChildOf(root.transform);
        }

        // A tab that shows the scan (every tab except Settings) is open and drawn.
        private bool ScanTabIsShown()
        {
            if (projectData == null)
                return false;
            if (currentTab == "")
                return scanScroll != null && scanScroll.panel != null;
            if (currentTab == "clean")
                return cleanScroll != null && cleanScroll.panel != null;
            if (currentTab == "copy")
                return copyScroll != null && copyScroll.panel != null;
            return currentTab == "colliders" && collidersScroll != null && collidersScroll.panel != null;
        }

        // Asks for a rescan. Never scans right away: the scan runs once, 300 ms after the last request.
        internal void ScheduleRescan()
        {
            if (rootVisualElement == null)
                return;

            if (!ScanTabIsShown())
            {
                // Nothing to update now: scan when the tab opens.
                scanDirty = true;
                // No data asset: no scan tab is ever shown, but the Copy tab still lists what is on the avatar.
                if (currentTab == "copy")
                    ScheduleCopyRefresh();
                return;
            }

            if (rescanItem == null)
                rescanItem = rootVisualElement.schedule.Execute(RescanNow).StartingIn(RescanDelayMs);
            else
                rescanItem.ExecuteLater(RescanDelayMs);
        }

        // A change on the Copy source: redraw the Copy tab 300 ms after the last change, no scan. When the tab is not shown
        // nothing is needed: BuildCopyTab clears the caches when it opens.
        internal void ScheduleCopyRefresh()
        {
            if (rootVisualElement == null || copyScroll == null || copyScroll.panel == null)
                return;
            if (copyRefreshItem == null)
                copyRefreshItem = rootVisualElement.schedule.Execute(RefreshCopy).StartingIn(RescanDelayMs);
            else
                copyRefreshItem.ExecuteLater(RescanDelayMs);
        }

        private void RescanNow()
        {
            if (!ScanTabIsShown())
            {
                scanDirty = true;
                return;
            }

            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                scanPaused = true;
                FillScanBody();
                return;
            }

            scanPaused = false;
            // Only the content of the Avatar tab is rebuilt (not the whole window), so the scroll position stays.
            RunScan(false);
        }
    }
}

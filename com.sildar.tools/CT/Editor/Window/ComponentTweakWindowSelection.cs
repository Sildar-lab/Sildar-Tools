using System;
using System.Collections.Generic;
using System.Reflection;
using Sildar.ToggleTweak.Editor;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sildar.ComponentTweak.Editor
{
    // Avatar tab: ticked rows become Unity's selection, so the Inspector shows and edits them.
    // Also the status lines above the list (tick count, messages, the locked-Inspector note).
    // Read only: CT only sets Selection.objects. It never changes the avatar, never locks or unlocks an Inspector.
    public partial class ComponentTweakWindow
    {
        // The lines under the selector buttons.
        [NonSerialized] private VisualElement treeStatus;

        // One short message (for example "Switched to Colliders...").
        private string treeMessage;

        // The ticks changed by the user: update Unity's selection, the rows and the status lines.
        private void OnTicksChanged(string message)
        {
            treeMessage = message;

            ApplyTicksToSelection();
            if (treeList != null)
                treeList.RefreshItems();
            UpdateTreeStatus();
        }

        // A click on a row's name (every tab): highlight the object in the Hierarchy and show it in the Inspector.
        // The ticks stay as they are; ticking a row again makes the ticked rows the selection.
        internal static void ShowObject(UnityEngine.Object target)
        {
            var component = target as Component;
            GameObject go = component != null ? component.gameObject : target as GameObject;
            if (go == null)
                return;
            EditorGUIUtility.PingObject(go);
            Selection.activeGameObject = go;
        }

        // A message without a tick change (for example "There are no unused colliders.").
        private void ShowTreeMessage(string message)
        {
            treeMessage = message;
            UpdateTreeStatus();
        }

        // The ticked components' GameObjects become Unity's selection. Unity's Inspector shows GameObjects, and the
        // VRChat editors for PhysBones and colliders edit all selected objects together when each one has that component.
        private void ApplyTicksToSelection()
        {
            var objects = new List<UnityEngine.Object>();
            var ids = new HashSet<int>();
            foreach (Component c in ticked)
            {
                if (c == null)
                    continue;
                GameObject go = c.gameObject;
                if (ids.Add(go.GetInstanceID()))
                    objects.Add(go);
            }
            Selection.objects = objects.ToArray();
        }

        // Rebuilds the status lines: tick count, message, the locked-Inspector note and the hint.
        private void UpdateTreeStatus()
        {
            if (treeStatus == null)
                return;
            treeStatus.Clear();

            // The count line is always there (empty while nothing is checked), so the first tick does not push the list down.
            treeStatus.Add(MakeTickCountLine(TickCountText()));

            if (!string.IsNullOrEmpty(treeMessage))
                treeStatus.Add(ToggleTweakUi.MakeLabel(treeMessage, ToggleTweakStyle.LightGrey, wrap: true, marginLeft: 3));

            if (ticked.Count > 0 && InspectorLockedOrClosed())
                treeStatus.Add(ToggleTweakUi.MakeLabel("The Inspector is locked or closed.",
                    ToggleTweakStyle.NoteText, wrap: true, marginLeft: 3));
        }

        // Fixed height of the "n PhysBones checked" line: the same with text and without.
        internal const float TickCountLineHeight = 14f;

        // "3 PhysBones checked", or "" while nothing is checked.
        private string TickCountText()
        {
            if (ticked.Count == 0)
                return "";
            string kind = TickedAreColliders() ? "collider" : "PhysBone";
            return ticked.Count + " " + kind + (ticked.Count == 1 ? "" : "s") + " checked";
        }

        internal static Label MakeTickCountLine(string text)
        {
            Label line = ToggleTweakUi.MakeLabel(text, ToggleTweakStyle.LightGrey, fontSize: 10, marginLeft: 3);
            line.style.height = TickCountLineHeight;
            line.style.minHeight = TickCountLineHeight;
            line.style.flexShrink = 0;
            return line;
        }

        // True when every open Inspector window is locked, or no Inspector window is open.
        // The lock state is read through reflection (it is not public). If that fails, only the
        // public lock flag of the shared tracker is used. Nothing is ever locked or unlocked here.
        private static bool InspectorLockedOrClosed()
        {
            try
            {
                Type inspectorType = typeof(EditorWindow).Assembly.GetType("UnityEditor.InspectorWindow");
                if (inspectorType != null)
                {
                    PropertyInfo lockedProperty = inspectorType.GetProperty("isLocked",
                        BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                    if (lockedProperty != null)
                    {
                        UnityEngine.Object[] windows = Resources.FindObjectsOfTypeAll(inspectorType);
                        if (windows.Length == 0)
                            return true;
                        foreach (UnityEngine.Object window in windows)
                            if (!(bool)lockedProperty.GetValue(window, null))
                                return false;
                        return true;
                    }
                }
            }
            catch (Exception)
            {
                // Fall through to the public flag.
            }

            try
            {
                return ActiveEditorTracker.sharedTracker.isLocked;
            }
            catch (Exception)
            {
                return false;
            }
        }
    }
}

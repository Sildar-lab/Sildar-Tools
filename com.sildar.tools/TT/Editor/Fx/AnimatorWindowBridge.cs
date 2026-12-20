using System;
using System.Reflection;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace Sildar.ToggleTweak.Editor
{
    // Opens an AnimatorController in Unity's Animator window and selects a layer. The window class (UnityEditor.Graphs.AnimatorControllerTool)
    // is internal, so the layer is chosen by reflection; when that fails the controller is still opened and the caller shows "Layer N: name".
    public static class AnimatorWindowBridge
    {
        private const string WindowTypeName = "UnityEditor.Graphs.AnimatorControllerTool";

        // True when the controller was opened. layerSelected is true only when the Animator window really switched to that layer.
        public static bool Open(AnimatorController controller, int layerIndex, out bool layerSelected)
        {
            layerSelected = false;
            if (controller == null)
                return false;
            try
            {
                if (!AssetDatabase.OpenAsset(controller))
                    return false;
            }
            catch (Exception)
            {
                return false;
            }
            if (layerIndex >= 0)
                layerSelected = TrySelectLayer(controller, layerIndex);
            return true;
        }

        // Sets selectedLayerIndex on the open Animator window that shows this controller. Never throws; false when the type, the property
        // or the window is missing or the index is outside the controller.
        public static bool TrySelectLayer(AnimatorController controller, int layerIndex)
        {
            try
            {
                if (controller == null || layerIndex < 0 || layerIndex >= controller.layers.Length)
                    return false;
                Type type = FindWindowType();
                if (type == null)
                    return false;
                PropertyInfo layerProp = type.GetProperty("selectedLayerIndex", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                PropertyInfo controllerProp = type.GetProperty("animatorController", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (layerProp == null || !layerProp.CanWrite || controllerProp == null)
                    return false;
                foreach (UnityEngine.Object o in Resources.FindObjectsOfTypeAll(type))
                {
                    if (!ReferenceEquals(controllerProp.GetValue(o, null), controller))
                        continue;
                    layerProp.SetValue(o, layerIndex, null);
                    var window = o as EditorWindow;
                    if (window != null)
                        window.Repaint();
                    return Equals(layerProp.GetValue(o, null), layerIndex);
                }
                return false;
            }
            catch (Exception)
            {
                return false;
            }
        }

        // The message line text: "Opened <controller>." plus the layer when it could not be selected.
        public static string Message(AnimatorController controller, int layerIndex, string layerName, bool opened, bool layerSelected)
        {
            if (!opened)
                return "Could not open the controller in the Animator window.";
            string text = "Opened " + (controller != null ? controller.name : "the controller") + " in the Animator window.";
            if (layerIndex >= 0 && !layerSelected)
                text += " Layer " + layerIndex + ": " + layerName;
            return text;
        }

        private static Type FindWindowType()
        {
            try
            {
                foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
                {
                    Type type = assembly.GetType(WindowTypeName, false);
                    if (type != null)
                        return type;
                }
            }
            catch (Exception)
            {
            }
            return null;
        }
    }
}

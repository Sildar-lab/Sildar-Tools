using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor.Animations;
using VRC.SDK3.Avatars.ScriptableObjects;

namespace Sildar.ToggleTweak.Editor
{
    // What a part of the avatar files is. Make TT copies, Import, takeover and Clean use it to keep away from what is not theirs.
    internal enum AvatarPartKind
    {
        // FX layer 0: Unity always plays it at full weight and the VRChat SDK copies its Avatar Mask into the descriptor.
        Base,
        // Layers with VRChat names (AllParts, Left Hand, ...) and the built-in parameters.
        Vrchat,
        // Layers that test GestureLeft / GestureRight (also with other parameters, like GesturesOn).
        Gestures,
        // Face tracking (VRCFT, usually Jerry's Templates): FT/v2/..., OSCm/..., EyeTrackingActive, ...
        FaceTracking,
        // Layers Toggle Tweak made ("TT ..." and the DBT layer).
        ToggleTweak,
        // Layers that drive a parameter of the menu: what Import can read and Apply takes over.
        CreatorToggle,
        // Everything else the creator made (idle, presets, contacts, AudioLink, ...).
        Other
    }

    // Read only: sorts FX layers, Expression Parameters and menu controls into AvatarPartKind.
    internal static class AvatarPartKinds
    {
        private static readonly HashSet<string> GestureParameters = new HashSet<string>
        {
            "GestureLeft", "GestureRight", "GestureLeftWeight", "GestureRightWeight"
        };

        // VRCFT flags of the common templates (Jerry's, Echo's). FacialExpressionsDisabled is set by FT to stop gesture faces.
        private static readonly HashSet<string> FaceTrackingFlags = new HashSet<string>
        {
            "EyeTrackingActive", "LipTrackingActive", "ExpressionTrackingActive", "EyeDilationActive", "EyeDilationEnable",
            "EyePuppetActive", "EyebrowTrackingActive", "TonguePuppetActive", "SyncEyes", "FacialExpressionsDisabled",
            "VisemesEnable", "EyeLocalSmoothness"
        };

        private static readonly HashSet<string> FaceTrackingLayerNames = new HashSet<string> { "Face_Tracking", "Tracking_State" };

        public static bool IsGestureParameter(string name) => !string.IsNullOrEmpty(name) && GestureParameters.Contains(name);

        public static bool IsFaceTrackingParameter(string name)
        {
            if (string.IsNullOrEmpty(name))
                return false;
            return name.Contains("/v2/") || name.StartsWith("v2/", StringComparison.Ordinal) ||
                   name.StartsWith("FT/", StringComparison.Ordinal) || name.StartsWith("OSCm/", StringComparison.Ordinal) ||
                   FaceTrackingFlags.Contains(name);
        }

        // Every parameter name used by the menu (controls and their sub-parameters, sub-menus included).
        public static HashSet<string> MenuParameters(VRCExpressionsMenu root)
        {
            var names = new HashSet<string>();
            var seen = new HashSet<VRCExpressionsMenu>();
            var stack = new Stack<VRCExpressionsMenu>();
            if (root != null)
                stack.Push(root);
            while (stack.Count > 0)
            {
                VRCExpressionsMenu menu = stack.Pop();
                if (menu == null || menu.controls == null || !seen.Add(menu))
                    continue;
                foreach (VRCExpressionsMenu.Control control in menu.controls)
                {
                    if (control == null)
                        continue;
                    if (control.parameter != null && !string.IsNullOrEmpty(control.parameter.name))
                        names.Add(control.parameter.name);
                    if (control.subParameters != null)
                        foreach (VRCExpressionsMenu.Control.Parameter p in control.subParameters)
                            if (p != null && !string.IsNullOrEmpty(p.name))
                                names.Add(p.name);
                    if (control.type == VRCExpressionsMenu.Control.ControlType.SubMenu && control.subMenu != null)
                        stack.Push(control.subMenu);
                }
            }
            return names;
        }

        // The parameters one layer really uses: conditions, active state parameters (speed, time, mirror, cycle) and the blend
        // parameters a tree reads. Unity fills an unused blend parameter with the first Float of the controller (often
        // GestureLeftWeight), so 1D trees with one motion, the Y of 1D trees and the X/Y of Direct trees are not counted.
        // Parameter drivers are not counted (they set parameters, they do not read them).
        public static HashSet<string> LayerParameters(AnimatorController fx, int index)
        {
            var names = new HashSet<string>();
            AnimatorControllerLayer layer = fx.layers[index];
            CollectMachine(layer.stateMachine, names, 0);
            if (layer.syncedLayerIndex >= 0 && layer.syncedLayerIndex < fx.layers.Length)
                foreach (AnimatorState state in MenuImportScanner.AllStates(fx.layers[layer.syncedLayerIndex].stateMachine))
                    CollectMotion(layer.GetOverrideMotion(state), names, 0);
            names.Remove("");
            return names;
        }

        private static void CollectMachine(AnimatorStateMachine machine, HashSet<string> names, int depth)
        {
            if (machine == null || depth > 16)
                return;
            foreach (AnimatorTransitionBase t in machine.anyStateTransitions) AddConditions(t, names);
            foreach (AnimatorTransitionBase t in machine.entryTransitions) AddConditions(t, names);
            foreach (ChildAnimatorState child in machine.states)
            {
                AnimatorState s = child.state;
                if (s == null)
                    continue;
                foreach (AnimatorTransitionBase t in s.transitions) AddConditions(t, names);
                if (s.speedParameterActive) names.Add(s.speedParameter);
                if (s.timeParameterActive) names.Add(s.timeParameter);
                if (s.mirrorParameterActive) names.Add(s.mirrorParameter);
                if (s.cycleOffsetParameterActive) names.Add(s.cycleOffsetParameter);
                CollectMotion(s.motion, names, 0);
            }
            foreach (ChildAnimatorStateMachine sub in machine.stateMachines)
            {
                foreach (AnimatorTransitionBase t in machine.GetStateMachineTransitions(sub.stateMachine)) AddConditions(t, names);
                CollectMachine(sub.stateMachine, names, depth + 1);
            }
        }

        private static void AddConditions(AnimatorTransitionBase t, HashSet<string> names)
        {
            if (t != null)
                foreach (AnimatorCondition c in t.conditions)
                    names.Add(c.parameter);
        }

        private static void CollectMotion(UnityEngine.Motion motion, HashSet<string> names, int depth)
        {
            var tree = motion as BlendTree;
            if (tree == null || depth > 8)
                return;
            switch (tree.blendType)
            {
                case BlendTreeType.Direct:
                    foreach (ChildMotion child in tree.children)
                        names.Add(child.directBlendParameter);
                    break;
                case BlendTreeType.Simple1D:
                    if (tree.children.Length > 1)
                        names.Add(tree.blendParameter);
                    break;
                default:
                    if (tree.children.Length > 1)
                    {
                        names.Add(tree.blendParameter);
                        names.Add(tree.blendParameterY);
                    }
                    break;
            }
            foreach (ChildMotion child in tree.children)
                CollectMotion(child.motion, names, depth + 1);
        }

        // menuParameters: from MenuParameters(the creator's main menu). Gesture-only menu Bools (GesturesOn) do not make a
        // gesture layer a creator toggle, because Gestures is checked first.
        public static AvatarPartKind LayerKind(AnimatorController fx, int index, ICollection<string> menuParameters)
        {
            if (index == 0)
                return AvatarPartKind.Base;
            string name = fx.layers[index].name;
            if (name == GameObjectToggleBuilder.DbtLayerName || name.StartsWith(GameObjectToggleBuilder.LayerPrefix, StringComparison.Ordinal))
                return AvatarPartKind.ToggleTweak;
            // Gestures first, also for layers with VRChat names (the test avatar's "Left Hand" / "Right Hand"): both are hands-off,
            // and the Make TT copies dialog then lists them as gestures.
            HashSet<string> used = LayerParameters(fx, index);
            if (used.Any(IsGestureParameter))
                return AvatarPartKind.Gestures;
            if (GameObjectToggleBuilder.IsProtectedLayerName(name))
                return AvatarPartKind.Vrchat;
            // Only the FT flags (EyeTrackingActive, ...) is a creator layer that pauses while tracking is on, like a Blink
            // that stops for eye tracking (audit T2, Brie: unticking Face tracking dropped the only blink). Face tracking
            // reads FT data (v2/, FT/, OSCm/) or has an FT template layer name.
            if (FaceTrackingLayerNames.Contains(name) || used.Any(p => IsFaceTrackingParameter(p) && !FaceTrackingFlags.Contains(p)))
                return AvatarPartKind.FaceTracking;
            if (menuParameters != null && used.Any(p => menuParameters.Contains(p) && !MenuParameterCheck.IsBuiltIn(p)))
                return AvatarPartKind.CreatorToggle;
            return AvatarPartKind.Other;
        }

        // Base, VRChat, Gestures and Face tracking layers are never imported, taken over, removed or cleaned by Toggle Tweak.
        public static bool IsHandsOff(AvatarPartKind kind) =>
            kind == AvatarPartKind.Base || kind == AvatarPartKind.Vrchat || kind == AvatarPartKind.Gestures || kind == AvatarPartKind.FaceTracking;

        public static bool IsHandsOffLayer(AnimatorController fx, int index, ICollection<string> menuParameters = null) =>
            fx != null && index >= 0 && index < fx.layers.Length && IsHandsOff(LayerKind(fx, index, menuParameters));

        public static AvatarPartKind ParameterKind(string name)
        {
            if (MenuParameterCheck.IsBuiltIn(name))
                return AvatarPartKind.Vrchat;
            if (IsGestureParameter(name))
                return AvatarPartKind.Gestures;
            if (IsFaceTrackingParameter(name))
                return AvatarPartKind.FaceTracking;
            if (!string.IsNullOrEmpty(name) && name.StartsWith(GameObjectToggleBuilder.ParameterPrefix, StringComparison.Ordinal))
                return AvatarPartKind.ToggleTweak;
            return AvatarPartKind.Other;
        }

        // A menu control on a face tracking parameter (or a sub-menu that holds only such controls).
        public static bool IsFaceTrackingControl(VRCExpressionsMenu.Control control) =>
            IsFaceTrackingControl(control, new HashSet<VRCExpressionsMenu>());

        private static bool IsFaceTrackingControl(VRCExpressionsMenu.Control control, HashSet<VRCExpressionsMenu> seen)
        {
            if (control == null)
                return false;
            if (control.type == VRCExpressionsMenu.Control.ControlType.SubMenu)
            {
                VRCExpressionsMenu menu = control.subMenu;
                if (menu == null || menu.controls == null || menu.controls.Count == 0 || !seen.Add(menu))
                    return false;
                return menu.controls.All(c => c != null && IsFaceTrackingControl(c, seen));
            }
            var names = new List<string>();
            if (control.parameter != null && !string.IsNullOrEmpty(control.parameter.name))
                names.Add(control.parameter.name);
            if (control.subParameters != null)
                names.AddRange(control.subParameters.Where(p => p != null && !string.IsNullOrEmpty(p.name)).Select(p => p.name));
            return names.Count > 0 && names.All(IsFaceTrackingParameter);
        }

        public static string Label(AvatarPartKind kind)
        {
            switch (kind)
            {
                case AvatarPartKind.Base: return "Base layer";
                case AvatarPartKind.Vrchat: return "VRChat";
                case AvatarPartKind.Gestures: return "Gestures";
                case AvatarPartKind.FaceTracking: return "Face tracking";
                case AvatarPartKind.ToggleTweak: return "Toggle Tweak";
                case AvatarPartKind.CreatorToggle: return "Creator toggle";
                default: return "Other creator layer";
            }
        }
    }
}

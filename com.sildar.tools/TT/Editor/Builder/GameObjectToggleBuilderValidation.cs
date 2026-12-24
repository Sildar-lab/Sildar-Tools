using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using VRC.SDK3.Avatars.Components;
using VRC.SDK3.Avatars.ScriptableObjects;

namespace Sildar.ToggleTweak.Editor
{
    // Checks and texts of action rows: ValidateActions (problems of a card's rows), GetStatus (the card's status dot:
    // applied, not applied, missing from avatar; MissingAvatarPart: a part deleted by hand) and DescribeAction (the row
    // text in plans and logs).
    internal static partial class GameObjectToggleBuilder
    {
        // True when the card has no rows but its clip (copied by Import with actions) still animates something.
        internal static bool HasClipOnlyContent(ToggleConfiguration toggle)
        {
            // The Reactions card (Eyes setup) has no rows by design: its clips and its layer are made by Eyes setup, so it is never
            // "no actions", also when a clip lost its curves (the next Update of Eyes setup writes it again).
            if (toggle.reactionSetup && toggle.eyeReactions != null && toggle.eyeReactions.Any(r => r != null && r.clip != null))
                return true;
            foreach (AnimationClip clip in ClipsOf(toggle))
                if (clip != null && (AnimationUtility.GetCurveBindings(clip).Length > 0 || AnimationUtility.GetObjectReferenceCurveBindings(clip).Length > 0))
                    return true;
            return false;
        }

        // Returns a list of problems with the actions of a toggle. An empty list means valid.
        public static List<string> ValidateActions(ToggleConfiguration toggle, GameObject avatar)
        {
            var issues = new List<string>();
            if (toggle.actions == null || toggle.actions.Count == 0)
            {
                // Imported with a clip whose curves have no row (for example only a position or scale): the clip does the work.
                if (!HasClipOnlyContent(toggle))
                    issues.Add("The toggle has no actions.");
                return issues;
            }

            var seen = new HashSet<string>();
            for (int i = 0; i < toggle.actions.Count; i++)
            {
                ToggleAction action = toggle.actions[i];
                string label = "Action " + (i + 1);

                if (action == null)
                {
                    issues.Add(label + " is empty.");
                    continue;
                }

                if (string.IsNullOrEmpty(action.targetPath))
                {
                    issues.Add(label + " has no target.");
                    continue;
                }

                if (toggle.kind == ToggleKind.Slider && action.actionType == ToggleActionType.GameObject)
                    issues.Add(label + ": a Radial can only change BlendShape and Material values. Use a toggle for GameObjects.");
                if (toggle.kind == ToggleKind.Slider && action.actionType == ToggleActionType.Component)
                    issues.Add(label + ": a Radial cannot turn components on and off. Use a toggle or a Choice card.");
                if (action.actionType == ToggleActionType.Component && string.IsNullOrEmpty(action.componentType))
                    issues.Add(label + ": choose a component.");
                if (action.IsTransformAction && action.transformProperty != "m_LocalPosition" &&
                    action.transformProperty != "localEulerAnglesRaw" && action.transformProperty != "m_LocalScale")
                    issues.Add(label + ": choose Position, Rotation or Scale.");
                if (toggle.kind == ToggleKind.Slider && action.actionType == ToggleActionType.MaterialSwap)
                    issues.Add(label + ": a Radial cannot swap materials (Unity cannot blend between materials). Use a toggle or a Choice card.");

                if (action.actionType == ToggleActionType.MaterialSwap)
                {
                    if (action.onMaterial == null)
                        issues.Add(label + ": choose the material for On.");
                    if (action.offMaterial == null)
                        issues.Add(label + ": choose the material for Off (normally the slot's original material).");
                }

                if (action.actionType == ToggleActionType.BlendShape && string.IsNullOrEmpty(action.blendShapeName))
                    issues.Add(label + ": choose a blend shape.");

                if (action.actionType == ToggleActionType.MaterialProperty)
                {
                    string nameProblem = ValidateMaterialPropertyName(action.materialProperty);
                    if (nameProblem != null)
                        issues.Add(label + ": " + nameProblem);
                }

                if (avatar != null)
                {
                    GameObject target = ResolveTarget(avatar, action.targetPath);
                    if (target == null)
                    {
                        issues.Add(label + ": '" + action.targetPath + ApplyProblems.TargetNotFound);
                    }
                    else if (action.actionType == ToggleActionType.BlendShape)
                    {
                        var renderer = target.GetComponent<SkinnedMeshRenderer>();
                        if (renderer == null || renderer.sharedMesh == null)
                            issues.Add(label + ": '" + target.name + "' has no SkinnedMeshRenderer with a mesh.");
                        else if (!string.IsNullOrEmpty(action.blendShapeName) &&
                                 renderer.sharedMesh.GetBlendShapeIndex(action.blendShapeName) < 0)
                            issues.Add(label + ": blend shape '" + action.blendShapeName + "' was not found on '" + target.name + "'.");
                    }
                    else if (action.actionType == ToggleActionType.MaterialProperty)
                    {
                        if (GetMaterialRenderer(avatar, action.targetPath) == null)
                            issues.Add(label + ": '" + target.name + "' has no SkinnedMeshRenderer or MeshRenderer.");
                    }
                    else if (action.actionType == ToggleActionType.Component && !string.IsNullOrEmpty(action.componentType))
                    {
                        Type componentType = FindComponentType(action.componentType);
                        if (componentType == null)
                            issues.Add(label + ": the component type '" + action.componentType + "' is not in this project.");
                        else if (target.GetComponent(componentType) == null)
                            issues.Add(label + ": '" + target.name + "' has no " + ComponentLabel(action.componentType) + ".");
                    }
                    else if (action.actionType == ToggleActionType.MaterialSwap)
                    {
                        Renderer swapRenderer = GetMaterialRenderer(avatar, action.targetPath);
                        if (swapRenderer == null)
                            issues.Add(label + ": '" + target.name + "' has no SkinnedMeshRenderer or MeshRenderer.");
                        else if (action.materialSlot < 0 || action.materialSlot >= swapRenderer.sharedMaterials.Length)
                            issues.Add(label + ": '" + target.name + "' has no material slot " + action.materialSlot + ".");
                    }
                }

                // A Choice card may change the same property in several rows (for different options).
                string key = action.BindingTypeName + "|" + action.targetPath + "|" + action.BindingProperty;
                if (!UsesOptions(toggle) && !seen.Add(key))
                    issues.Add(label + " changes the same property as another action of this toggle.");
            }

            if (UsesOptions(toggle))
                AddChoiceRowConflicts(toggle, issues);

            return issues;
        }

        public static string DescribeAction(ToggleAction action)
        {
            if (action.actionType == ToggleActionType.BlendShape)
                return "BlendShape '" + action.blendShapeName + "' on '" + action.targetPath + "': " +
                       action.onValue.ToString("0.##") + " when on, " + action.offValue.ToString("0.##") + " when off";

            if (action.actionType == ToggleActionType.Component)
                return "Component " + ComponentLabel(action.componentType) + " on '" + action.targetPath + "': " +
                       (action.activeWhenOn ? "on when the toggle is on, off when off" : "off when the toggle is on, on when off");

            if (action.actionType == ToggleActionType.MaterialSwap)
                return "Material swap, slot " + action.materialSlot + " on '" + action.targetPath + "': '" +
                       (action.onMaterial != null ? action.onMaterial.name : "(none)") + "' when on, '" +
                       (action.offMaterial != null ? action.offMaterial.name : "(none)") + "' when off";

            if (action.actionType == ToggleActionType.MaterialProperty)
                return "Material property '" + action.materialProperty + "' on '" + action.targetPath + "' (" +
                       action.BindingTypeName + "): " +
                       (action.IsColorAction
                           ? ColorHex.Format(action.onColor) + " when on, " + ColorHex.Format(action.offColor) + " when off"
                           : action.onValue.ToString("0.##") + " when on, " + action.offValue.ToString("0.##") + " when off");

            if (action.IsTransformAction)
                return TransformLabel(action.transformProperty) + " of '" + action.targetPath + "': " +
                       FormatVector(action.onVector) + " when on, " + FormatVector(action.offVector) + " when off";

            return "GameObject '" + action.targetPath + "': " +
                   (action.activeWhenOn ? "active when on, hidden when off" : "hidden when on, active when off");
        }

        // "Position" / "Rotation" / "Scale" for a Transform action's property.
        public static string TransformLabel(string property)
        {
            return property == "m_LocalPosition" ? "Position" : property == "localEulerAnglesRaw" ? "Rotation" : "Scale";
        }

        public static string FormatVector(Vector3 v)
        {
            return "(" + v.x.ToString("0.###") + ", " + v.y.ToString("0.###") + ", " + v.z.ToString("0.###") + ")";
        }

        public static ToggleStatus GetStatus(ToggleConfiguration toggle, GameObject avatar)
        {
            return GetStatus(toggle, avatar, false);
        }

        // ignoreMenuMove: true = a card that was only moved after its Apply counts as applied (BatchApply uses it to tell a
        // menu-only change from a full one). Otherwise a moved card is "not applied": its menu is not changed yet.
        internal static ToggleStatus GetStatus(ToggleConfiguration toggle, GameObject avatar, bool ignoreMenuMove)
        {
            if (avatar == null)
                return ToggleStatus.NoAvatar;

            if ((toggle.actions == null || toggle.actions.Count == 0) && !HasClipOnlyContent(toggle))
                return ToggleStatus.NoActions;

            if (ValidateActions(toggle, avatar).Count > 0)
                return ToggleStatus.InvalidActions;

            if (!toggle.applied || (toggle.menuMoved && !ignoreMenuMove))
                return ToggleStatus.NotApplied;

            // The saved flag is checked against the real avatar: the FX layer must still exist.
            // Combined DBT: the child of this toggle must still be in the 'TT DBT' layer.
            bool hasLayer = !string.IsNullOrEmpty(toggle.layerName);
            if (hasLayer || toggle.inDbt)
            {
                VRCAvatarDescriptor descriptor = AvatarDescriptorUtility.GetDescriptor(avatar);
                AnimatorController controller = GetFxAnimatorController(descriptor);
                if (controller != null)
                {
                    if (hasLayer && FindLayerIndex(controller, toggle.layerName) < 0)
                        return ToggleStatus.MissingFromAvatar;
                    if (toggle.inDbt && !DbtHasChild(controller, toggle.parameterName))
                        return ToggleStatus.MissingFromAvatar;
                    if (MissingAvatarPart(toggle, descriptor, controller) != null)
                        return ToggleStatus.MissingFromAvatar;
                    if (LiveOrderChanged(controller, toggle))
                        return ToggleStatus.NotApplied;
                }
            }
            else
            {
                // Applied, but neither an own layer nor a DBT entry: Sync DBT cleared its stale DBT flag. Apply builds it again.
                return ToggleStatus.MissingFromAvatar;
            }

            return ToggleStatus.Applied;
        }

        // What a hand edit took from an applied card, or null when nothing is missing: its FX layer has no states, the
        // Animator parameter or the Expression parameter is gone, or no menu control (on any page reachable from the
        // avatar's menu) uses the parameter. Apply builds each of them again. Read only.
        internal static string MissingAvatarPart(ToggleConfiguration toggle, VRCAvatarDescriptor descriptor, AnimatorController controller)
        {
            if (toggle == null || descriptor == null || controller == null)
                return null;

            if (!string.IsNullOrEmpty(toggle.layerName))
            {
                int index = FindLayerIndex(controller, toggle.layerName);
                if (index >= 0)
                {
                    AnimatorStateMachine machine = controller.layers[index].stateMachine;
                    if (machine == null || machine.states.Length == 0)
                        return "FX layer '" + toggle.layerName + "' has no states";
                }
            }

            string name = toggle.parameterName;
            if (string.IsNullOrEmpty(name) || IsSwitchless(toggle))
                return null;
            if (!controller.parameters.Any(p => p.name == name))
                return "Animator parameter '" + name + "' is missing";

            VRCExpressionParameters expressions = descriptor.expressionParameters;
            if (expressions != null && (expressions.parameters == null || !expressions.parameters.Any(p => p != null && p.name == name)))
                return "Expression parameter '" + name + "' is missing";

            if (descriptor.expressionsMenu != null && !MenuUsesParameter(descriptor.expressionsMenu, name))
                return "no menu control uses '" + name + "'";
            return null;
        }

        // True when a control on the menu or a page below it sets the parameter (its own or a Radial's sub parameter).
        private static bool MenuUsesParameter(VRCExpressionsMenu rootMenu, string name)
        {
            var pages = new List<VRCExpressionsMenu>();
            CollectMenuPages(rootMenu, pages, new HashSet<VRCExpressionsMenu>());
            foreach (VRCExpressionsMenu page in pages)
                foreach (VRCExpressionsMenu.Control control in page.controls)
                {
                    if (control == null)
                        continue;
                    if (control.parameter != null && control.parameter.name == name)
                        return true;
                    if (control.subParameters != null && control.subParameters.Any(p => p != null && p.name == name))
                        return true;
                }
            return false;
        }
    }
}

using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using VRC.SDK3.Avatars.Components;

namespace Sildar.ToggleTweak.Editor
{
    // The checks every "resolve the avatar" step shares (toggle Apply, preset Apply, Remove, Apply rules). Each caller keeps
    // its own order of errors; these only stop the same lines from being written four times.
    internal static partial class GameObjectToggleBuilder
    {
        // Project, avatar and descriptor; with checkAssetRoot also the asset folder. Null = stop (the error is added).
        private static VRCAvatarDescriptor ResolveBase(ToggleTweakProjectData project, GameObject avatar, List<string> errors, bool checkAssetRoot)
        {
            if (project == null) { errors.Add("No Toggle Tweak data."); return null; }
            ToggleAssetManager.RepairRoot(project); // the folder may have been renamed or moved
            if (avatar == null) { errors.Add("Select the avatar in the Settings tab first."); return null; }
            VRCAvatarDescriptor descriptor = AvatarDescriptorUtility.GetDescriptor(avatar);
            if (descriptor == null)
            {
                errors.Add("Add a VRC Avatar Descriptor to the avatar.");
                return null;
            }
            if (checkAssetRoot && (string.IsNullOrEmpty(project.assetRoot) || !AssetDatabase.IsValidFolder(project.assetRoot)))
                errors.Add("Asset folder '" + project.assetRoot + "' not found. Choose a valid folder.");
            return descriptor;
        }

        // 'Customize' must be on and the FX layer must hold a normal Animator Controller. Returns it, or null (errors added).
        private static AnimatorController AddFxProblems(VRCAvatarDescriptor descriptor, List<string> errors)
        {
            if (!descriptor.customizeAnimationLayers)
                errors.Add("In the Avatar Descriptor, turn on 'Customize' for the playable layers.");

            VRCAvatarDescriptor.CustomAnimLayer fx = default(VRCAvatarDescriptor.CustomAnimLayer);
            bool foundFx = false;
            foreach (VRCAvatarDescriptor.CustomAnimLayer layer in descriptor.baseAnimationLayers)
            {
                if (layer.type == VRCAvatarDescriptor.AnimLayerType.FX)
                {
                    fx = layer;
                    foundFx = true;
                }
            }

            if (!foundFx || fx.isDefault || fx.animatorController == null)
            {
                errors.Add("Assign a custom FX controller in the Avatar Descriptor.");
                return null;
            }
            if (fx.animatorController is AnimatorOverrideController)
            {
                errors.Add("The FX layer uses an Animator Override Controller, which is not supported. Use a normal Animator Controller.");
                return null;
            }
            var controller = fx.animatorController as AnimatorController;
            if (controller == null)
                errors.Add("The FX controller could not be read as an Animator Controller.");
            return controller;
        }

        // The menu group of a card and the groups above it. noun = "toggle" / "preset" (for the message); missingError is
        // added when the group no longer exists (null = say nothing). Cycles and too deep nesting are errors.
        private static void ResolveGroupChain(ToggleTweakProjectData project, string groupId, string noun, string missingError,
                                              List<string> errors, out ToggleGroup group, out List<ToggleGroup> chain)
        {
            group = null;
            chain = new List<ToggleGroup>(); // Empty for a card without a group (as Context.chain starts).
            if (string.IsNullOrEmpty(groupId))
                return;
            group = project.groups.FirstOrDefault(g => g != null && g.Id == groupId);
            if (group == null)
            {
                if (missingError != null)
                    errors.Add(missingError);
                return;
            }
            List<ToggleGroup> found = GetGroupChain(project, group, out string chainError);
            if (found == null)
                errors.Add(chainError);
            else
                chain = found;
            foreach (ToggleGroup chainGroup in chain)
                if (AvatarDuplicateFiles.IsShared(chainGroup.subMenu))
                    errors.Add("The menu '" + chainGroup.groupName + "' is used by several avatars, because an add-on fills it. Put this " + noun +
                               " in another menu.");
            foreach (ToggleGroup chainGroup in chain)
                if (string.IsNullOrWhiteSpace(chainGroup.groupName))
                    errors.Add("A menu of this " + noun + " needs a name. The menu name becomes the sub-menu name.");
        }
    }
}

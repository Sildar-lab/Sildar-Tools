using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sildar.ToggleTweak.Editor
{
    // New menus, cards and action rows (CreateGroup, CreateToggle, AddAction, RemoveAction) and the project check
    // behind the validation message (ValidateProject: avatar, asset folder, menu names, shared parameters, action rows).
    public partial class ToggleTweakWindow : EditorWindow
    {
        private void CreateGroup()
        {
            Undo.RecordObject(projectData, "Toggle Tweak: Create Toggle Menu");
            var group = new ToggleGroup { groupName = "New Menu" };
            group.EnsureId();
            group.collapsed = false;
            projectData.groups.Add(group);
            MarkDirty();
            RevealNewRow(group.Id);
        }

        // A new menu inside the menu 'parent'. A full menu offers a "-->" sub-menu, like a new toggle does.
        private void CreateGroupIn(ToggleGroup parent)
        {
            ToggleGroup room;
            if (!ResolveRoomIn(parent, null, out room))
                return;

            if (room != null && GroupDepth(room) + 1 > GameObjectToggleBuilder.MaxGroupDepth)
            {
                EditorUtility.DisplayDialog(ToggleTweakUi.DialogTitle,
                    "Menus can be nested only " + GameObjectToggleBuilder.MaxGroupDepth + " levels deep. Put the new menu in another menu.", "OK");
                return;
            }

            Undo.RecordObject(projectData, "Toggle Tweak: Create Menu");
            var group = new ToggleGroup { groupName = "New Menu", parentGroupId = room != null ? room.Id : parent.Id };
            group.EnsureId();
            projectData.groups.Add(group);
            parent.collapsed = false;
            if (room != null)
                room.collapsed = false;
            group.collapsed = false;
            MarkDirty();
            RevealNewRow(group.Id);
        }

        // The toolbar button: a new toggle at the root level.
        private void CreateToggle()
        {
            CreateToggleIn(null);
        }

        // Name field of this toggle gets the keyboard focus after the next rebuild (a new toggle).
        private string focusNameToggleId;

        // A new toggle in the group (null = root level). It is shown, and its name is ready to type.
        private void CreateToggleIn(ToggleGroup group)
        {
            if (avatarRoot == null)
            {
                RequireAvatar(AvatarSelectMessage);
                return;
            }

            GameObject target = Selection.activeGameObject;
            if (target != null && !IsValidTarget(target))
                target = null;

            // A full group menu offers a "-->" sub-menu. The new toggle goes where there is room.
            if (group != null)
            {
                ToggleGroup roomGroup;
                if (!ResolveRoomIn(group, null, out roomGroup))
                    return;
                group = roomGroup;
            }

            Undo.RecordObject(projectData, "Toggle Tweak: Create Toggle");
            var toggle = new ToggleConfiguration
            {
                toggleName = target != null ? target.name : "New Toggle",
                defaultEnabled = target == null || target.activeSelf
            };

            if (target != null)
            {
                toggle.actions.Add(new ToggleAction
                {
                    actionType = ToggleActionType.GameObject,
                    targetPath = AvatarDescriptorUtility.PathOf(target.transform, avatarRoot.transform)
                });
            }

            toggle.EnsureId();
            toggle.collapsed = false;
            if (group != null)
            {
                toggle.groupId = group.Id;
                group.collapsed = false;
            }
            projectData.toggles.Add(toggle);

            focusNameToggleId = toggle.Id;
            MarkDirty();

            RevealNewRow(toggle.Id);
        }

        // "+" > Reaction at the root level.
        private void CreateReaction()
        {
            CreateReactionIn(null);
        }

        // A new Reaction card (liveSetup) in the group (null = root level). Nothing is picked under "Driven by" and it has
        // no rows: the object selected in the scene is not taken, since most values can not move an object. The menu switch
        // is on and starts on (the data defaults).
        private void CreateReactionIn(ToggleGroup group)
        {
            if (avatarRoot == null)
            {
                RequireAvatar(AvatarSelectMessage);
                return;
            }

            // The menu switch takes a place in the menu: a full menu offers a "-->" sub-menu, like a new toggle does.
            if (group != null)
            {
                ToggleGroup roomGroup;
                if (!ResolveRoomIn(group, null, out roomGroup))
                    return;
                group = roomGroup;
            }

            Undo.RecordObject(projectData, "Toggle Tweak: Create Reaction");
            var card = new ToggleConfiguration { toggleName = "New Reaction", liveSetup = true };
            card.EnsureId();
            card.collapsed = false;
            if (group != null)
            {
                card.groupId = group.Id;
                group.collapsed = false;
            }
            projectData.toggles.Add(card);

            focusNameToggleId = card.Id;
            MarkDirty();

            RevealNewRow(card.Id);
        }

        private void AddAction(ToggleConfiguration toggle, ToggleActionType type)
        {
            Undo.RecordObject(projectData, "Toggle Tweak: Add Toggle Action");

            var action = new ToggleAction { actionType = type };

            // A material property is often a 0..1 value, so the default is 1 when on and 0 when off.
            if (type == ToggleActionType.MaterialProperty)
                action.onValue = 1f;

            // Transform: the selected object, its current scale as On and Off (change On, then Apply).
            GameObject selectedObject = Selection.activeGameObject;
            if (type == ToggleActionType.Transform && selectedObject != null && IsValidTarget(selectedObject))
            {
                action.targetPath = AvatarDescriptorUtility.PathOf(selectedObject.transform, avatarRoot.transform);
                SetTransformFromScene(action);
            }

            // Use the selected object as a starting target when it fits the action type.
            GameObject selected = Selection.activeGameObject;
            if (selected != null && IsValidTarget(selected) &&
                (type == ToggleActionType.GameObject ||
                 (type == ToggleActionType.BlendShape && selected.GetComponent<SkinnedMeshRenderer>() != null) ||
                 ((type == ToggleActionType.MaterialProperty || type == ToggleActionType.MaterialSwap) &&
                  GameObjectToggleBuilder.GetRendererTypeName(selected.GetComponent<Renderer>()) != null)))
            {
                action.targetPath = AvatarDescriptorUtility.PathOf(selected.transform, avatarRoot.transform);
                if (type == ToggleActionType.MaterialProperty || type == ToggleActionType.MaterialSwap)
                    action.rendererTypeName = GameObjectToggleBuilder.GetRendererTypeName(selected.GetComponent<Renderer>());
                if (type == ToggleActionType.MaterialSwap)
                    SetSwapSlot(action, selected.GetComponent<Renderer>(), 0);
            }

            // Component: the selected object, if it has a component that can be turned on and off.
            if (type == ToggleActionType.Component && selected != null && IsValidTarget(selected) &&
                GameObjectToggleBuilder.ToggleableComponents(selected).Count > 0)
            {
                action.targetPath = AvatarDescriptorUtility.PathOf(selected.transform, avatarRoot.transform);
                ChooseFirstComponent(action, selected);
            }

            if (toggle.kind == ToggleKind.Choice)
                AssignNewRowChoiceValue(toggle, action);
            else if (toggle.kind == ToggleKind.Puppet)
                SeedPuppetRow(action, false);

            toggle.actions.Add(action);
            toggle.applied = false;
            MarkDirty();
            RebuildList();
        }

        private void RemoveAction(ToggleConfiguration toggle, ToggleAction action)
        {
            EditToggle(toggle, "Toggle Tweak: Remove Toggle Action", () =>
            {
                toggle.actions.Remove(action);
            });
        }

        // ----------------------------------------------------------- validation

        private bool IsValidTarget(GameObject candidate)
        {
            return avatarRoot != null &&
                   candidate != null &&
                   candidate.scene.IsValid() &&
                   candidate != avatarRoot &&
                   candidate.transform.IsChildOf(avatarRoot.transform);
        }

        // Locked-material properties that a clip of the FX already animates (one entry per action); shown as one info line.
        private readonly List<string> creatorAnimatedNotes = new List<string>();
        private UnityEditor.Animations.AnimatorController creatorAnimatedFx;
        private HashSet<string> creatorAnimatedCache;

        private bool IsAnimatedByFx(AnimatedMarkIssue issue)
        {
            if (issue == null || !issue.lockedOnly || projectData == null || avatarRoot == null)
                return false;
            VRC.SDK3.Avatars.Components.VRCAvatarDescriptor descriptor = AvatarDescriptorUtility.GetDescriptor(avatarRoot);
            UnityEditor.Animations.AnimatorController fx = descriptor == null ? null : AvatarDescriptorUtility.GetFxController(descriptor, true);
            if (fx == null)
                return false;
            // The clip scan is slow on a big avatar: one scan per validation (ValidateProject clears the cache, so a clip
            // edited since the last check is always read again); the row icons reuse it between validations.
            if (creatorAnimatedCache == null || fx != creatorAnimatedFx)
            {
                creatorAnimatedCache = ShaderAdapters.AnimatedByClips(fx);
                creatorAnimatedFx = fx;
            }
            return ShaderAdapters.IsAnimatedByClips(issue, creatorAnimatedCache);
        }

        private List<string> ValidateProject()
        {
            issueEntries.Clear();
            creatorAnimatedNotes.Clear();
            creatorAnimatedCache = null;

            if (avatarRoot == null)
                AddIssue("Avatar root is missing.", null, null);
            else if (!AvatarDescriptorUtility.HasDescriptor(avatarRoot))
                AddIssue("Add a VRC Avatar Descriptor to the avatar.", null, null);

            if (string.IsNullOrEmpty(projectData.assetRoot) ||
                !AssetDatabase.IsValidFolder(projectData.assetRoot))
                AddIssue("Asset folder '" + projectData.assetRoot + "' not found. Choose a valid folder.", null, null);

            var groupNames = new HashSet<string>();
            foreach (ToggleGroup group in projectData.groups)
            {
                if (group == null)
                {
                    AddIssue("A menu is empty.", null, null);
                    continue;
                }

                var chainIssues = new List<string>();
                AddGroupChainIssues(group, chainIssues);
                foreach (string chainIssue in chainIssues)
                    AddIssue(chainIssue, null, group);

                if (string.IsNullOrWhiteSpace(group.groupName))
                    AddIssue("A menu has no name. The menu name becomes the sub-menu name.", null, group);
                // Only two menus with the same name in the same parent menu are a problem (you cannot tell them apart in game).
                // The same name in different places (Clothes/Tops and Colors/Tops) is fine: menu files get unique names (dcain, 2026-11-10).
                else if (!groupNames.Add((group.parentGroupId ?? "") + "|" + group.groupName.Trim()))
                    AddIssue("Two menus in the same menu are named '" + group.groupName + "'. Use different names.", null, group);
            }

            var ids = new HashSet<string>();
            // Parameter name -> owner. Options of one choice list share one Int parameter on purpose.
            var parameterOwners = new Dictionary<string, string>();
            foreach (ToggleConfiguration toggle in projectData.toggles)
            {
                if (toggle == null)
                {
                    AddIssue("A toggle configuration is empty.", null, null);
                    continue;
                }

                string label = string.IsNullOrEmpty(toggle.toggleName) ? "(no name)" : toggle.toggleName;

                if (string.IsNullOrEmpty(toggle.Id) || !ids.Add(toggle.Id))
                    AddIssue(label + " has a missing or duplicate ID.", toggle, null);

                if (string.IsNullOrEmpty(toggle.toggleName))
                    AddIssue("A toggle has no name.", toggle, null);

                foreach (string problem in GameObjectToggleBuilder.ValidateActions(toggle, avatarRoot))
                {
                    IssueEntry actionEntry = AddIssue(label + ": " + problem, toggle, null);
                    foreach (ToggleAction action in toggle.actions)
                    {
                        if (action != null && !string.IsNullOrEmpty(action.targetPath) &&
                            problem.Contains("'" + action.targetPath + ApplyProblems.TargetNotFound))
                            actionEntry.brokenAction = action;
                    }
                }

                foreach (AnimatedMarkIssue animated in ShaderAdapters.FindAnimatedIssues(toggle, avatarRoot))
                {
                    if (IsAnimatedByFx(animated))
                        creatorAnimatedNotes.Add(MaterialPropertyName.Base(animated.action.materialProperty));
                    else
                        AddIssue(label + ": " + animated.text, toggle, null).animatedIssue = animated;
                }

                string usedName = (toggle.parameterName ?? "").Trim();
                if (usedName.Length > 0)
                {
                    if (parameterOwners.TryGetValue(usedName, out string existingOwner))
                        AddIssue(ParameterShareText(existingOwner, "t:" + label, usedName), toggle, null);
                    else
                        parameterOwners[usedName] = "t:" + label;
                }
            }

            foreach (PresetConfiguration preset in projectData.presets)
            {
                string presetName = preset == null ? "" : (preset.parameterName ?? "").Trim();
                if (presetName.Length == 0)
                    continue;
                string presetLabel = string.IsNullOrEmpty(preset.presetName) ? "(no name)" : preset.presetName;
                if (parameterOwners.TryGetValue(presetName, out string firstOwner))
                    AddIssue(ParameterShareText(firstOwner, "p:" + presetLabel, presetName), null, null);
                else
                    parameterOwners[presetName] = "p:" + presetLabel;
            }

            // Menu controls that use parameters which are not defined.
            VRC.SDK3.Avatars.Components.VRCAvatarDescriptor descriptor = avatarRoot != null
                ? AvatarDescriptorUtility.GetDescriptor(avatarRoot)
                : null;
            if (descriptor != null)
            {
                foreach (MenuParameterIssue menuIssue in MenuParameterCheck.Check(descriptor.expressionsMenu, descriptor.expressionParameters))
                    AddIssue(menuIssue.text, null, null).menuIssue = menuIssue;
            }

            RebuildIssueMaps();
            return issueEntries.Select(e => e.text).ToList();
        }

        // Owners are written as 't:Name' (toggle) or 'p:Name' (preset).
        private static string ParameterShareText(string first, string second, string parameter)
        {
            bool firstPreset = first.StartsWith("p:");
            bool secondPreset = second.StartsWith("p:");
            string a = first.Substring(2);
            string b = second.Substring(2);
            string head;
            if (!firstPreset && !secondPreset) head = "Toggles " + a + " and " + b;
            else if (firstPreset && secondPreset) head = "Presets " + a + " and " + b;
            else head = "Toggle " + (firstPreset ? b : a) + " and preset " + (firstPreset ? a : b);
            return head + " use the same parameter '" + parameter + "'.";
        }
    }
}

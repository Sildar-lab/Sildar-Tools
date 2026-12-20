using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using VRC.SDK3.Avatars.Components;

namespace Sildar.ToggleTweak.Editor
{
    // Fixes that the validation message offers:
    // "Find object" for an action whose target is not found under the avatar,
    // and the fixes for menu controls that use undefined parameters.
    public partial class ToggleTweakWindow
    {
        // ------------------------------------------------------- find object again

        private void ShowTargetFixMenu(IssueEntry entry, VisualElement anchor)
        {
            ToggleAction action = entry.brokenAction;
            if (action == null || avatarRoot == null)
                return;

            List<string> paths = FindTargetCandidates(action);
            if (paths.Count == 0)
            {
                EditorUtility.DisplayDialog(
                    ToggleTweakUi.DialogTitle,
                    "No object with the name '" + LastSegment(action.targetPath) + "' was found under the avatar.\n\n" +
                    "Open the toggle and choose the target by hand.",
                    "OK");
                return;
            }

            var menu = new GenericMenu();
            foreach (string path in paths)
            {
                string captured = path;
                menu.AddItem(new GUIContent("Use: " + path.Replace("/", "∕")), false, () => UseNewTarget(entry, captured));
            }
            menu.DropDown(anchor.worldBound);
        }

        private static string LastSegment(string path)
        {
            if (string.IsNullOrEmpty(path))
                return "";
            int index = path.LastIndexOf('/');
            return index >= 0 ? path.Substring(index + 1) : path;
        }

        // Objects under the avatar with the same name as the last part of the old path.
        // For a BlendShape action the object also needs a mesh with that blendshape.
        private List<string> FindTargetCandidates(ToggleAction action)
        {
            var result = new List<string>();
            string wanted = LastSegment(action.targetPath);

            foreach (Transform t in avatarRoot.GetComponentsInChildren<Transform>(true))
            {
                if (t == avatarRoot.transform)
                    continue;
                if (!string.Equals(t.name, wanted, System.StringComparison.OrdinalIgnoreCase))
                    continue;

                if (action.actionType == ToggleActionType.BlendShape)
                {
                    var renderer = t.GetComponent<SkinnedMeshRenderer>();
                    if (renderer == null || renderer.sharedMesh == null ||
                        (!string.IsNullOrEmpty(action.blendShapeName) &&
                         renderer.sharedMesh.GetBlendShapeIndex(action.blendShapeName) < 0))
                        continue;
                }
                else if (action.actionType == ToggleActionType.MaterialProperty || action.actionType == ToggleActionType.MaterialSwap)
                {
                    if (t.GetComponent<Renderer>() == null)
                        continue;
                }
                else if (action.actionType == ToggleActionType.Component)
                {
                    System.Type componentType = GameObjectToggleBuilder.FindComponentType(action.componentType);
                    if (componentType == null || t.GetComponent(componentType) == null)
                        continue;
                }

                result.Add(AvatarDescriptorUtility.PathOf(t, avatarRoot.transform));
            }

            // Renamed object: for a BlendShape action, offer the meshes that have this blendshape.
            if (result.Count == 0 && action.actionType == ToggleActionType.BlendShape &&
                !string.IsNullOrEmpty(action.blendShapeName))
            {
                foreach (SkinnedMeshRenderer renderer in avatarRoot.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    if (renderer.sharedMesh != null && renderer.sharedMesh.GetBlendShapeIndex(action.blendShapeName) >= 0)
                        result.Add(AvatarDescriptorUtility.PathOf(renderer.transform, avatarRoot.transform));
                    if (result.Count >= 12)
                        break;
                }
            }

            return result.Distinct().ToList();
        }

        private void UseNewTarget(IssueEntry entry, string path)
        {
            Undo.RecordObject(projectData, "Toggle Tweak: Change action target");
            entry.brokenAction.targetPath = path;

            // The clips still have the old path. Apply writes them again.
            if (entry.toggle != null)
                entry.toggle.applied = false;

            MarkDirty();
            RebuildList();
            UpdateValidation();
        }

        // ------------------------------------------------------- animated mark (Poiyomi)

        // Selects (and pings) the material of the issue on its renderer: the one the issue text names, else the first.
        private void SelectIssueMaterial(AnimatedMarkIssue issue)
        {
            Renderer renderer = avatarRoot != null ? GameObjectToggleBuilder.GetMaterialRenderer(avatarRoot, issue.action.targetPath) : null;
            if (renderer == null)
                return;
            List<Material> materials = renderer.sharedMaterials.Where(m => m != null).Distinct().ToList();
            Material pick = materials.FirstOrDefault(m => (issue.text ?? "").Contains(m.name)) ?? materials.FirstOrDefault();
            if (pick == null)
                return;
            Selection.activeObject = pick;
            EditorGUIUtility.PingObject(pick);
        }

        private void ConfirmAnimatedFix(IssueEntry entry)
        {
            AnimatedMarkIssue issue = entry.animatedIssue;
            if (issue == null || !issue.CanFix)
                return;

            if (issue.fix == AnimatedFix.UseRenamedName)
            {
                // A row of this card already uses the renamed name on the same object: renaming would make two rows change
                // the same property (Apply fails), so offer to remove this row instead (Snezha '.theme', 2026-11-11).
                ToggleAction twin = entry.toggle == null || entry.toggle.kind == ToggleKind.Choice || entry.toggle.actions == null ? null
                    : entry.toggle.actions.FirstOrDefault(a => a != null && a != issue.action && a.actionType == issue.action.actionType &&
                                                               a.targetPath == issue.action.targetPath && a.materialProperty == issue.renamedName);
                if (twin != null)
                {
                    string remove = "Another row of this toggle already changes '" + issue.renamedName + "' on the same object, so this row " +
                                    "('" + issue.property + "') is not needed.\n\nRemove this row? The other row stays. " +
                                    "Click Apply on the toggle afterwards to update its clips.";
                    if (!EditorUtility.DisplayDialog(ToggleTweakUi.DialogTitle, remove, "Remove row", "Cancel"))
                        return;
                    EditToggle(entry.toggle, "Toggle Tweak: Remove row", () =>
                    {
                        entry.toggle.actions.Remove(issue.action);
                    });
                    UpdateValidation();
                    return;
                }

                string question = "Change the property of this action from '" + issue.property + "' to '" + issue.renamedName + "'?\n\n" +
                                  "This is the name the property has after the material is locked. " +
                                  "Click Apply on the toggle afterwards to update its clips.";
                if (!EditorUtility.DisplayDialog(ToggleTweakUi.DialogTitle, question, "Change", "Cancel"))
                    return;

                Undo.RecordObject(projectData, "Toggle Tweak: Use renamed property name");
                issue.action.materialProperty = issue.renamedName;
                if (entry.toggle != null)
                    entry.toggle.applied = false;
                MarkDirty();
                RebuildList();
                UpdateValidation();
                return;
            }

            if (issue.NeedsUnlock)
            {
                // Every issue of this kind in the list: one unlock / lock per material for all of them.
                List<AnimatedMarkIssue> all = issueEntries
                    .Where(e => e.animatedIssue != null && e.animatedIssue.NeedsUnlock)
                    .Select(e => e.animatedIssue).ToList();
                int allMaterials = all.SelectMany(i => i.fixable).Distinct().Count();
                string lockedList = string.Join("\n", issue.fixable.Select(m => "- " + m.name + "  (" + AssetDatabase.GetAssetPath(m) + ")").ToArray());
                string ask = "Unlock these materials, mark '" + issue.baseProperty + "' as " + issue.UnlockMark + ", and lock them again?\n\n" + lockedList + "\n\n" +
                             "This uses " + issue.adapterName + "'s own lock and unlock (the same as the Lock button in its inspector). " +
                             "Locking makes new optimized shaders, which can take a moment. The look does not change; the property can then " +
                             "be animated, so the toggle works in game. " + CopyNote() + " " +
                             "Ctrl+Z does not undo the locking." +
                             (all.Count > 1 ? "\n\n'Fix all " + all.Count + "' fixes every such row in the list (" + allMaterials + " materials, each locked once)." : "");
                int choice = all.Count > 1
                    ? EditorUtility.DisplayDialogComplex(ToggleTweakUi.DialogTitle, ask, "Fix this one", "Cancel", "Fix all " + all.Count)
                    : (EditorUtility.DisplayDialog(ToggleTweakUi.DialogTitle, ask, "Unlock and mark", "Cancel") ? 0 : 1);
                if (choice == 1)
                    return;
                List<AnimatedMarkIssue> chosen = choice == 2 ? all : new List<AnimatedMarkIssue> { issue };
                if (!SwitchToCopies(chosen, "Unlock, mark, lock"))
                    return;
                int wanted = chosen.Sum(i => i.fixable.Count);
                int done = ShaderAdapters.UnlockMarkLock(chosen);
                ActionLog.Add("Unlock, mark, lock", "Marked " + done + " of " + wanted + " material properties as Animated (" + chosen.Count + " rows).",
                    done == wanted ? ActionLevel.Ok : ActionLevel.Warning);
                if (done < wanted)
                    EditorUtility.DisplayDialog(ToggleTweakUi.DialogTitle,
                        "Marked " + done + " of " + wanted + ". See the Console for materials that could not be unlocked.", "OK");
                RebuildList();
                UpdateValidation();
                return;
            }

            string mark = issue.fix == AnimatedFix.MarkRenamed ? "Renamed" : "Animated";
            string list = string.Join("\n", issue.fixable.Select(m => "- " + m.name + "  (" + AssetDatabase.GetAssetPath(m) + ")").ToArray());
            string message = "Mark '" + issue.baseProperty + "' as " + mark + " in these materials?\n\n" + list + "\n\n" +
                             "Only a tag in the material changes (the same as right-clicking the property in the " +
                             issue.adapterName + " inspector). The look does not change. " + CopyNote() + " " +
                             "You can undo the slot switch with Ctrl+Z.";

            if (!EditorUtility.DisplayDialog(ToggleTweakUi.DialogTitle, message, "Mark", "Cancel"))
                return;
            if (!SwitchToCopies(new List<AnimatedMarkIssue> { issue }, "Mark as " + mark))
                return;

            int changed = ShaderAdapters.Fix(issue);
            if (changed < issue.fixable.Count)
                EditorUtility.DisplayDialog(ToggleTweakUi.DialogTitle,
                    "Marked " + changed + " of " + issue.fixable.Count + " materials as " + mark + ". The others are locked now.", "OK");

            RebuildList();
            UpdateValidation();
        }

        private string CopyNote()
        {
            return "TT makes TT_ copies of these materials in " + ToggleAssetManager.DuplicatesFolder(projectData, avatarRoot) +
                   " and the avatar uses them; the creator's files are not changed.";
        }

        // ADR 2026-11-26: a mark goes on the avatar's TT_ copy. The issues' fixable lists hold the copies afterwards.
        private bool SwitchToCopies(List<AnimatedMarkIssue> issues, string title)
        {
            List<Material> creators = issues.SelectMany(i => i.fixable).Where(m => m != null && !AvatarCopies.IsTtCopy(m)).Distinct().ToList();
            var newPaths = new List<string>();
            if (!MaterialCopies.UseCopiesForIssues(avatarRoot, issues, ChooseDuplicateFolder(), newPaths, out string failed))
            {
                ActionLog.Add(title, "Could not make a TT_ copy of " + failed + ". Nothing was changed.", ActionLevel.Warning);
                EditorUtility.DisplayDialog(ToggleTweakUi.DialogTitle, "'" + title + "' stopped: could not make a TT_ copy of " + failed + ".\n\nNothing was changed.", "OK");
                return false;
            }
            if (newPaths.Count > 0)
                MaterialCopies.WarnSwapBack(projectData, avatarRoot, creators);
            return true;
        }

        // ------------------------------------------------------- menu parameters

        private void ConfirmMenuFix(MenuParameterIssue issue)
        {
            VRCAvatarDescriptor descriptor = AvatarDescriptorUtility.GetDescriptor(avatarRoot);
            if (descriptor == null || issue == null)
                return;

            string refusal = MenuParameterCheck.FixRefusal(descriptor.expressionParameters, issue);
            if (refusal != null)
            {
                EditorUtility.DisplayDialog(ToggleTweakUi.DialogTitle, "Cannot fix the menu parameter.\n\n" + refusal + "\n\nNothing was changed.", "OK");
                return;
            }

            string message;
            if (issue.fix == MenuParameterFix.Clear)
            {
                message = "Clear the parameter name '" + issue.parameter + "' of the control '" + issue.control.name + "'?\n\n" +
                          "Menu asset that will change:\n" + AssetDatabase.GetAssetPath(issue.menu);
            }
            else
            {
                int cost = issue.fix == MenuParameterFix.AddBool ? 1 : 8;
                int current = descriptor.expressionParameters != null ? descriptor.expressionParameters.CalcTotalCost() : 0;
                message = "Add the " + issue.fix.ToString().Replace("Add", "") + " parameter '" + issue.parameter +
                          "' to the Expression Parameters?\n\n" +
                          "Asset that will change:\n" + AssetDatabase.GetAssetPath(descriptor.expressionParameters) + "\n\n" +
                          "It is saved and synced. The sync budget changes from " + current + " to " + (current + cost) +
                          " of " + VRC.SDK3.Avatars.ScriptableObjects.VRCExpressionParameters.MAX_PARAMETER_COST + ".\n" +
                          "The type was guessed from the menu values. If it is wrong, set the right parameter by hand.";
            }

            if (!EditorUtility.DisplayDialog(ToggleTweakUi.DialogTitle, message, "Fix", "Cancel"))
                return;

            if (!MenuParameterCheck.ApplyFix(descriptor.expressionParameters, issue))
            {
                ActionLog.Add("Fix menu parameter", "Nothing was changed: the fix for '" + issue.parameter + "' did not apply.", ActionLevel.Warning);
                EditorUtility.DisplayDialog(ToggleTweakUi.DialogTitle, "The menu parameter was not fixed. Nothing was changed.", "OK");
                return;
            }
            RebuildList();
            UpdateValidation();
        }
    }
}

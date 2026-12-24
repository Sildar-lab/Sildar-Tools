using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using VRC.SDK3.Avatars.Components;
using VRC.SDK3.Avatars.ScriptableObjects;

namespace Sildar.ToggleTweak.Editor
{
    // The steps of GameObjectToggleBuilder.Remove (nested RemoveRun), moved out of GameObjectToggleBuilderRemoval.cs unchanged.

    internal static partial class GameObjectToggleBuilder
    {
        // The steps of Remove. The fields have the names of the old locals of Remove, so every step reads as it did
        // inside the one long method; Remove creates the run inside its try block, then calls the steps in this order.
        private sealed class RemoveRun
        {
            public ToggleTweakProjectData project;
            public ToggleConfiguration toggle;
            public GameObject avatar;
            public bool keepClips;
            public bool keepFiles;
            public RemovalContext c;
            public RemovalPlan plan;
            public List<UnityEngine.Object> undoObjects;
            public RemovalInfo info;
            public List<ToggleConfiguration> partners;
            public List<string> deletePaths;
            public bool creatorBack;
            public List<string> restoredLines;

            // Every asset the Undo group must restore (menus, the shared Vector defaults clip).
            public void CollectUndoObjects()
            {
                undoObjects = new List<UnityEngine.Object> { project, c.parameters, c.menu, c.controller };
                foreach (VRCExpressionsMenu page in AllMenuAssets(project, c.menu))
                    if (!undoObjects.Contains(page))
                        undoObjects.Add(page);
                // The shared Vector defaults clip is rewritten below (EnsureVectorDefaultsLayer): Ctrl+Z brings its curves back.
                AnimationClip vectorDefaults = ExistingVectorDefaultsClip(project);
                if (vectorDefaults != null && !undoObjects.Contains(vectorDefaults))
                    undoObjects.Add(vectorDefaults);
                Undo.RegisterCompleteObjectUndo(undoObjects.ToArray(), "Remove Toggle Tweak: " + toggle.toggleName);
            }

            // What the toggle owns on the avatar, the exclusive partners to rebuild, the file list.
            public void Analyze()
            {
                info = AnalyzeRemoval(project, toggle, c);
                // Exclusive partners whose "Off (other on)" state waits for this card: rebuilt below, without it.
                partners = ExclusivePartners(project, toggle, c.controller);

                deletePaths = new List<string>();
            }

            // The FX layer, or the creator layers put back in its place.
            public void RemoveFxLayer()
            {
                // 1. FX layer (only if it still has the expected structure).
                creatorBack = false;
                if (info.layerIndex >= 0 && info.layerRemovable)
                {
                    // Blink setup card: the creator's layer takes the place of the TT layer (copied, same Undo group).
                    if (info.restore != null)
                        creatorBack = RestoreCreatorLayer(c.controller, info.layerIndex, toggle.loopSourceLayer, info.restore);
                    // Reactions card: the creator layers it replaced take its place (the first) and follow it (the others).
                    if (toggle.reactionSetup && info.reactionRestores.Count > 0)
                    {
                        List<string> back = RestoreReactionLayers(c.controller, toggle, info.layerIndex, info.reactionRestores);
                        creatorBack = back.Count > 0;
                        if (creatorBack)
                            foreach (EyeReaction reaction in toggle.eyeReactions)
                                if (reaction != null && back.Contains(reaction.sourceLayer))
                                    reaction.sourceLayer = "";
                    }
                    if (!creatorBack)
                        RemoveLayerWithTrees(c.controller, info.layerIndex);
                }
            }

            // Combined DBT: only the child of this toggle.
            public void RemoveCombinedDbtChild()
            {
                // 1b. Combined DBT: only the child of this toggle. The shared layer goes when it becomes empty.
                if (info.dbtChild)
                    RemoveDbtChild(c.controller, toggle.parameterName);
            }

            // The toggle's own parameter, only if nothing else uses it.
            public void RemoveOwnParameters()
            {
                // 2. Parameters (only if nothing else uses them).
                if (!string.IsNullOrEmpty(info.parameterName) && !info.parametersInUse && !info.external)
                {
                    AnimatorControllerParameter[] animParams = c.controller.parameters;
                    for (int i = 0; i < animParams.Length; i++)
                    {
                        if (animParams[i].name == info.parameterName && !info.animParamNotAdded)
                        {
                            c.controller.RemoveParameter(i);
                            break;
                        }
                    }

                    List<VRCExpressionParameters.Parameter> list = c.parameters.parameters.ToList();
                    if (list.RemoveAll(p => p != null && p.name == info.parameterName) > 0)
                        c.parameters.parameters = list.ToArray();
                }
            }

            // Puppet card: the other parameters, each only when nothing else uses it.
            public void RemoveExtraParameters()
            {
                // 2a. Puppet card: the other parameters, each only when nothing else uses it.
                if (!info.external)
                {
                    foreach (ExtraParameter extra in info.extraParameters)
                    {
                        if (extra.users.Count > 0)
                            continue;
                        AnimatorControllerParameter[] animParams = c.controller.parameters;
                        for (int i = 0; i < animParams.Length; i++)
                        {
                            if (animParams[i].name == extra.name)
                            {
                                c.controller.RemoveParameter(i);
                                break;
                            }
                        }

                        List<VRCExpressionParameters.Parameter> list = c.parameters.parameters.ToList();
                        if (list.RemoveAll(p => p != null && p.name == extra.name) > 0)
                            c.parameters.parameters = list.ToArray();
                    }
                }
            }

            // Reaction card: the value and pause parameters it added, each only when nothing else uses it.
            public void RemoveLiveParameters()
            {
                foreach (ExtraParameter extra in info.liveParameters)
                {
                    if (extra.users.Count == 0)
                        c.controller.RemoveParameter(Array.FindIndex(c.controller.parameters, p => p.name == extra.name));
                    else if (extra.heir != null && !extra.heir.live.addedParameters.Contains(extra.name))
                        extra.heir.live.addedParameters.Add(extra.name);
                }
            }

            // Blink setup: the creator's parameter comes back with its layer.
            public void RestoreBlinkParameter()
            {
                // 2b. Blink setup: the creator's parameter comes back with its layer (never the old menu button).
                restoredLines = new List<string>();
                if (creatorBack)
                {
                    restoredLines = RestoreCreatorParameter(c.controller, c.parameters, toggle.loopSourceParameter);
                    toggle.loopSourceLayer = "";
                    toggle.loopSourceParameter = "";
                }
            }

            // The menu control, the Choice buttons, then empty pages and group menus.
            public void RemoveMenuParts()
            {
                // 3. Menu control, then empty pages and empty group menus.
                if (info.control != null)
                    RemoveControlAndCleanup(project, c.menu, info.control, deletePaths);
                RemoveChoiceButtonsAndCleanup(project, c.menu, info, deletePaths);
            }

            // The clip files of this toggle go to the delete list and the toggle forgets them.
            public void ForgetClipFiles()
            {
                // The clip files of this toggle are deleted too, unless its layer stays on the avatar.
                if (!keepClips && !keepFiles && (info.layerIndex < 0 || info.layerRemovable))
                {
                    AddClipFilesToDelete(project, toggle, deletePaths);
                    toggle.onClip = null;
                    toggle.offClip = null;
                    if (toggle.choiceOptions != null)
                        foreach (ChoiceOption option in toggle.choiceOptions)
                            if (option != null)
                                option.clip = null;
                    toggle.puppetDiffClips = new List<AnimationClip>();
                    // Reactions card: the clips it made go; a Use clip stays in the entry (it is the person's).
                    if (toggle.eyeReactions != null)
                        foreach (EyeReaction reaction in toggle.eyeReactions)
                            if (reaction != null && reaction.created)
                                reaction.clip = null;
                }
            }

            // A Choice card: its menu files go too.
            public void ForgetChoiceMenu()
            {
                // A Choice card: its menu files go too.
                if (!keepFiles && IsChoiceCard(toggle) && toggle.choiceMenu != null)
                {
                    foreach (VRCExpressionsMenu page in GetCardPages(toggle))
                        AddMenuFileToDelete(project, page, deletePaths);
                    toggle.choiceMenu = null;
                    toggle.choiceMenuPages = new List<VRCExpressionsMenu>();
                }
            }

            // The configuration stays, so the toggle can be applied again.
            public void ResetAppliedState()
            {
                // 4. The configuration stays, so the toggle can be applied again.
                toggle.applied = false;
                toggle.inDbt = false;
                toggle.layerName = "";
                // A parameter name that was typed by the user stays, so the toggle can be applied again.
                if (!info.external)
                {
                    toggle.parameterName = "";
                    if (IsPuppet(toggle))
                        toggle.puppetParameters = new List<string>();
                }
                toggle.parameterIsExternal = false;
                toggle.appliedBindings = new List<AppliedBinding>();
                // Taken, handed to another card, or kept for another user: none of them is this card's to remove anymore.
                if (toggle.liveSetup && toggle.live != null)
                    toggle.live.addedParameters.Clear();
            }

            // Exclusive partners and the Vector defaults layer are rebuilt without this toggle.
            public void RebuildPartnersAndVectorDefaults()
            {
                bool partnerWriteDefaults = DetectWriteDefaults(c.controller, out _, out _);
                foreach (ToggleConfiguration partner in partners)
                    if (!partner.inDbt && !string.IsNullOrEmpty(partner.layerName))
                        EnsureOffOtherOnStateOf(project, c.controller, partner, partner.parameterName, partnerWriteDefaults);

                // The Vector defaults layer only keeps Vectors that toggles on the avatar still use.
                EnsureVectorDefaultsLayer(project, avatar, c.controller, DetectWriteDefaults(c.controller, out _, out _));
            }

            // Mark dirty, save, delete the listed files, record the final Undo state.
            public void SaveAndDeleteFiles()
            {
                EditorUtility.SetDirty(c.controller);
                EditorUtility.SetDirty(c.parameters);
                foreach (VRCExpressionsMenu page in AllMenuAssets(project, c.menu))
                    EditorUtility.SetDirty(page);
                EditorUtility.SetDirty(project);
                AssetDatabase.SaveAssets();
                if (!keepFiles)
                    DeleteToggleTweakFiles(project, deletePaths);

                RecordFinalState(undoObjects.ToArray());
            }

            // The message of a successful Remove.
            public string Message()
            {
                string message = "Removed '" + toggle.toggleName + "' from the avatar.\n\n" + plan.ToText();
                if (restoredLines.Count > 0)
                    message += "\n\n" + string.Join("\n", restoredLines);
                return message;
            }
        }
    }
}

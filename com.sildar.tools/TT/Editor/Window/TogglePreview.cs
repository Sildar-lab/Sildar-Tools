using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace Sildar.ToggleTweak.Editor
{
    // Scene view preview of ONE Radial (Float) toggle. Nothing is saved: blend shape weights are set on the
    // SkinnedMeshRenderer and material values go into a MaterialPropertyBlock per material slot (the same technique
    // as the live preview of the Multi-Radial window). The original weights and blocks are stored and put back on Stop.
    // The Multi-Radial window keeps its own preview code (not changed).
    internal static class TogglePreview
    {
        private class BlendEntry
        {
            public SkinnedMeshRenderer renderer;
            public int index;
            public float offValue;
            public float onValue;
        }

        private class MaterialEntry
        {
            public Renderer renderer;
            public int slot;
            public string property;
            public bool isColor;
            public float offValue;
            public float onValue;
            public Color offColor;
            public Color onColor;
        }

        private class SavedWeight
        {
            public SkinnedMeshRenderer renderer;
            public int index;
            public float weight;
        }

        private class SavedBlock
        {
            public Renderer renderer;
            public int slot;
            public MaterialPropertyBlock block; // null = the slot had no block
        }

        private static readonly List<BlendEntry> blends = new List<BlendEntry>();
        private static readonly List<MaterialEntry> materials = new List<MaterialEntry>();
        private static readonly List<SavedWeight> savedWeights = new List<SavedWeight>();
        private static readonly List<SavedBlock> savedBlocks = new List<SavedBlock>();
        private static readonly Dictionary<VisualElement, string> live = new Dictionary<VisualElement, string>();
        private static bool hooked;

        public static string ActiveId { get; private set; }
        public static float Value { get; private set; }

        // True when the running preview is a Bool toggle preview (a sampled clip in AnimationMode). Only ONE preview
        // (Radial or Bool) runs at a time: starting one resets the other.
        // The kind of the running preview. Choice and Preset also use AnimationMode (one clip in memory).
        public enum PreviewMode { None, Radial, Bool, Choice, Preset, Puppet, Reaction }
        public static PreviewMode ActiveMode { get; private set; }
        public static bool ActiveIsBool { get { return ActiveMode == PreviewMode.Bool; } }
        private static bool animActive; // an AnimationMode session of ours runs (Bool, Choice or Preset)

        // The option value that the running Choice preview shows.
        public static int ChoiceValue { get; private set; }
        private static AnimationClip boolClip;
        private static bool animationModeStartedByUs;
        private static Scene boolScene;
        private static MethodInfo clearDirtiness;

        // Raised when the preview starts or stops, so the buttons can update themselves.
        public static event Action Changed;

        // Raised when the slider position moves (SetValue), so a Radial row's preview tag can follow the value. Changed is
        // not raised then (it redraws more than a tag).
        public static event Action ValueChanged;

        public static bool IsActiveFor(string id)
        {
            return ActiveId != null && ActiveId == id;
        }

        // ---------------------------------------------------------------- UI controls register here

        public static void ControlAttached(VisualElement key, string id)
        {
            live[key] = id;
        }

        public static void ControlDetached(VisualElement key)
        {
            live.Remove(key);
            if (ActiveId == null)
                return;
            // After the redraw is finished: if no button of the previewed toggle is left, the preview is reset.
            EditorApplication.delayCall += () =>
            {
                if (ActiveId != null && !live.Values.Contains(ActiveId))
                    Stop();
            };
        }

        // ---------------------------------------------------------------- checks

        // Null when the toggle can be previewed, otherwise the reason (for the tooltip of the disabled button).
        public static string CannotPreview(ToggleConfiguration toggle, GameObject avatar)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                return "Preview is not available in Play mode.";
            if (avatar == null)
                return "Select the avatar in the Settings tab first.";
            if (toggle.actions == null || toggle.actions.Count(a => a != null) == 0)
                return "This toggle has no actions.";

            int usable = 0;
            foreach (ToggleAction action in toggle.actions)
            {
                if (action == null)
                    continue;
                if (action.actionType == ToggleActionType.BlendShape)
                {
                    SkinnedMeshRenderer renderer = GameObjectToggleBuilder.GetRenderer(avatar, action.targetPath);
                    if (renderer == null || renderer.sharedMesh == null)
                        return "A target object or renderer is missing ("+ action.targetPath + ").";
                    if (renderer.sharedMesh.GetBlendShapeIndex(action.blendShapeName) < 0)
                        return "The blend shape '" + action.blendShapeName + "' was not found.";
                    usable++;
                }
                else if (action.actionType == ToggleActionType.MaterialProperty)
                {
                    if (GameObjectToggleBuilder.GetMaterialRenderer(avatar, action.targetPath) == null)
                        return "A target object or renderer is missing (" + action.targetPath + ").";
                    usable++;
                }
            }
            return usable == 0 ? "This toggle has no blend shape or Material property action." : null;
        }

        // ---------------------------------------------------------------- Bool toggle preview (AnimationMode)

        // The state the Bool preview shows: the Default state (Default on = the On look, Default off = the Off look).
        // Pressing the Default box while the preview runs restarts it with the other state. A Reaction card has no
        // Default box: its preview is always the full On look.
        public static bool BoolShowsOn(ToggleConfiguration toggle)
        {
            return toggle.liveSetup || toggle.defaultEnabled;
        }

        // Null when the Bool toggle can be previewed, otherwise the reason. skippedNote is null or a text about skipped actions.
        public static string CannotPreviewBool(ToggleConfiguration toggle, GameObject avatar, out string skippedNote)
        {
            skippedNote = null;
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                return "Preview is not available in Play mode.";
            if (avatar == null)
                return "Select the avatar in the Settings tab first.";
            if (toggle.actions == null || toggle.actions.Count(a => a != null) == 0)
                return "This toggle has no actions.";
            // The Animation window (preview or recording) uses the same AnimationMode: do not take it over.
            if (AnimationMode.InAnimationMode() && !animationModeStartedByUs)
                return "The Animation window is in preview or recording mode. Stop it first.";

            var skipped = new List<string>();
            string reason = GameObjectToggleBuilder.AnalyzeBoolPreview(toggle, avatar, BoolShowsOn(toggle), skipped);
            if (reason == null && skipped.Count > 0)
                skippedNote = string.Join("; ", skipped.ToArray());
            return reason;
        }

        // Shows the Default state (On or Off look) on the avatar. A running preview is reset first.
        // No Undo entry, no asset: the clip lives in memory and AnimationMode puts every value back itself.
        public static bool StartBool(GameObject avatar, ToggleConfiguration toggle)
        {
            Stop();
            if (CannotPreviewBool(toggle, avatar, out string skippedNote) != null)
                return false;
            AnimationClip clip = GameObjectToggleBuilder.BuildPreviewClip(toggle, avatar, BoolShowsOn(toggle));
            if (clip == null)
                return false;
            Hook();

            boolClip = clip;
            boolScene = avatar.scene;
            ActiveId = toggle.Id;
            ActiveMode = PreviewMode.Bool;
            animActive = true;
            try
            {
                // If sampling marks the scene dirty and it was clean before, the flag is cleared again.
                KeepSceneClean(boolScene, () =>
                {
                    AnimationMode.StartAnimationMode();
                    animationModeStartedByUs = true;
                    AnimationMode.BeginSampling();
                    AnimationMode.SampleAnimationClip(avatar, clip, 0f);
                    AnimationMode.EndSampling();
                });
            }
            catch (Exception exception)
            {
                Debug.LogWarning("Toggle Tweak: the preview could not start. " + exception.Message);
                Stop();
                return false;
            }
            SceneView.RepaintAll();
            if (Changed != null)
                Changed();
            return true;
        }

        // Restarts with the current data of the toggle (after an edit).
        public static void RestartBool(GameObject avatar, ToggleConfiguration toggle)
        {
            if (!StartBool(avatar, toggle) && Changed != null)
                Changed();
        }

        private static void StopBool()
        {
            if (!animActive)
                return;
            KeepSceneClean(boolScene, () =>
            {
                // Puts back every animated value (active flag, blend shape, property blocks, sharedMaterials, enabled).
                if (animationModeStartedByUs && AnimationMode.InAnimationMode())
                    AnimationMode.StopAnimationMode();
            });
            animationModeStartedByUs = false;
            if (boolClip != null)
                UnityEngine.Object.DestroyImmediate(boolClip);
            boolClip = null;
            animActive = false;
        }

        // Runs an action. If the scene was clean before and the action made it dirty, the dirty flag is cleared again.
        // A scene that was already dirty (a real edit by the user) is never touched.
        private static void KeepSceneClean(Scene scene, Action action)
        {
            bool track = scene.IsValid() && scene.isLoaded;
            bool wasDirty = track && scene.isDirty;
            action();
            if (track && !wasDirty && scene.isDirty)
                ClearDirty(scene);
        }

        private static void ClearDirty(Scene scene)
        {
            try
            {
                if (clearDirtiness == null)
                    clearDirtiness = typeof(EditorSceneManager).GetMethod("ClearSceneDirtiness",
                        BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic, null, new[] { typeof(Scene) }, null);
                if (clearDirtiness != null)
                    clearDirtiness.Invoke(null, new object[] { scene });
            }
            catch (Exception)
            {
                // The flag stays set. The preview itself is not affected.
            }
        }

        // ---------------------------------------------------------------- Choice and Preset preview (AnimationMode)

        // Samples one clip in AnimationMode (the same way as the Bool preview). The clip is kept until StopBool.
        private static bool StartAnim(GameObject avatar, string id, PreviewMode mode, AnimationClip clip)
        {
            Hook();
            boolClip = clip;
            boolScene = avatar.scene;
            ActiveId = id;
            ActiveMode = mode;
            animActive = true;
            try
            {
                KeepSceneClean(boolScene, () =>
                {
                    AnimationMode.StartAnimationMode();
                    animationModeStartedByUs = true;
                    AnimationMode.BeginSampling();
                    AnimationMode.SampleAnimationClip(avatar, clip, 0f);
                    AnimationMode.EndSampling();
                });
            }
            catch (Exception exception)
            {
                Debug.LogWarning("Toggle Tweak: the preview could not start. " + exception.Message);
                Stop();
                return false;
            }
            SceneView.RepaintAll();
            return true;
        }

        private static string CannotPreviewAnimBase(GameObject avatar)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                return "Preview is not available in Play mode.";
            if (avatar == null)
                return "Select the avatar in the Settings tab first.";
            // The Animation window (preview or recording) uses the same AnimationMode: do not take it over.
            if (AnimationMode.InAnimationMode() && !animationModeStartedByUs)
                return "The Animation window is in preview or recording mode. Stop it first.";
            return null;
        }

        // ---------------------------------------------------------------- Eyes setup reaction preview (AnimationMode)

        // The id prefix of the Eyes setup dialog's preview buttons ("eyes:<reaction>").
        public const string ReactionIdPrefix = "eyes:";

        // Null when a reaction preview can start on this avatar, otherwise the reason (the clip itself is checked by the caller).
        public static string CannotPreviewReaction(GameObject avatar)
        {
            return CannotPreviewAnimBase(avatar);
        }

        // Shows the reaction's clip on the avatar. A running preview is reset first. The preview OWNS the clip: it is destroyed on Stop,
        // so the caller passes a copy in memory, never the person's own clip. Nothing is saved.
        public static bool StartReaction(GameObject avatar, string id, AnimationClip clip)
        {
            Stop();
            if (clip == null)
                return false;
            if (CannotPreviewReaction(avatar) != null)
            {
                UnityEngine.Object.DestroyImmediate(clip);
                return false;
            }
            if (!StartAnim(avatar, id, PreviewMode.Reaction, clip))
                return false;
            if (Changed != null)
                Changed();
            return true;
        }

        public static bool IsReactionActive(string id)
        {
            return ActiveMode == PreviewMode.Reaction && IsActiveFor(id);
        }

        // True while any Eyes setup preview runs (the dialog stops it when it closes).
        public static bool IsAnyReactionActive()
        {
            return ActiveMode == PreviewMode.Reaction && ActiveId != null && ActiveId.StartsWith(ReactionIdPrefix, StringComparison.Ordinal);
        }

        public static List<ChoiceOption> ChoiceOptionsOf(ToggleConfiguration toggle)
        {
            return (toggle.choiceOptions ?? new List<ChoiceOption>()).Where(o => o != null).OrderBy(o => o.value).ToList();
        }

        // The option shown first: the first option that is not the Default option (or the Default if it is the only one).
        public static int InitialChoiceValue(ToggleConfiguration toggle)
        {
            List<ChoiceOption> options = ChoiceOptionsOf(toggle);
            foreach (ChoiceOption option in options)
                if (option.value != toggle.defaultChoice)
                    return option.value;
            return options.Count > 0 ? options[0].value : 0;
        }

        // Null when the Choice toggle can be previewed, otherwise the reason. skippedNote is null or a text about skipped actions.
        public static string CannotPreviewChoice(ToggleConfiguration toggle, GameObject avatar, out string skippedNote)
        {
            skippedNote = null;
            string basic = CannotPreviewAnimBase(avatar);
            if (basic != null)
                return basic;
            if (ChoiceOptionsOf(toggle).Count == 0)
                return "This Choice toggle has no options.";
            if (toggle.actions == null || toggle.actions.Count(a => a != null) == 0)
                return "This toggle has no actions.";

            var skipped = new List<string>();
            string reason = GameObjectToggleBuilder.AnalyzeChoicePreview(toggle, avatar, InitialChoiceValue(toggle), skipped);
            if (reason == null && skipped.Count > 0)
                skippedNote = string.Join("; ", skipped.Distinct().ToArray());
            return reason;
        }

        // Shows the state of one option on the avatar. A running preview is reset first. Nothing is saved.
        public static bool StartChoice(GameObject avatar, ToggleConfiguration toggle, int value)
        {
            Stop();
            if (CannotPreviewChoice(toggle, avatar, out string skippedNote) != null)
                return false;
            if (toggle.FindChoiceOption(value) == null)
                value = InitialChoiceValue(toggle);
            AnimationClip clip = GameObjectToggleBuilder.BuildChoicePreviewClip(toggle, avatar, value);
            if (clip == null)
                return false;
            ChoiceValue = value;
            if (!StartAnim(avatar, toggle.Id, PreviewMode.Choice, clip))
                return false;
            if (Changed != null)
                Changed();
            return true;
        }

        // Switches the running Choice preview to another option at once (the old state is put back first).
        public static void SetChoice(GameObject avatar, ToggleConfiguration toggle, int value)
        {
            if (ActiveMode != PreviewMode.Choice || ActiveId != toggle.Id)
                return;
            AnimationClip clip = GameObjectToggleBuilder.BuildChoicePreviewClip(toggle, avatar, value);
            if (clip == null)
            {
                Stop();
                return;
            }
            StopBool();
            ChoiceValue = value;
            if (StartAnim(avatar, toggle.Id, PreviewMode.Choice, clip) && Changed != null)
                Changed();
        }

        // Restarts with the current data of the toggle (after an edit), same option if it still exists.
        public static void RestartChoice(GameObject avatar, ToggleConfiguration toggle)
        {
            int keep = ChoiceValue;
            if (!StartChoice(avatar, toggle, keep) && Changed != null)
                Changed();
        }

        // ---------------------------------------------------------------- Puppet preview (AnimationMode, the pad)

        // The pad place the running Puppet preview shows (x right, y up, -1..1).
        public static Vector2 PuppetPad { get; private set; }

        // Null when the puppet card can be previewed, otherwise the reason. skippedNote is null or a text about skipped rows.
        public static string CannotPreviewPuppet(ToggleConfiguration toggle, GameObject avatar, out string skippedNote)
        {
            skippedNote = null;
            string basic = CannotPreviewAnimBase(avatar);
            if (basic != null)
                return basic;
            if (toggle.actions == null || toggle.actions.Count(a => a != null) == 0)
                return "This puppet has no rows.";
            var skipped = new List<string>();
            string reason = GameObjectToggleBuilder.AnalyzePuppetPreview(toggle, avatar, skipped);
            if (reason == null && skipped.Count > 0)
                skippedNote = string.Join("; ", skipped.Distinct().ToArray());
            return reason;
        }

        // Shows the puppet at a pad place (the centre when pad is zero). A running preview is reset first. Nothing is saved.
        public static bool StartPuppet(GameObject avatar, ToggleConfiguration toggle, Vector2 pad)
        {
            Stop();
            if (CannotPreviewPuppet(toggle, avatar, out string skippedNote) != null)
                return false;
            AnimationClip clip = GameObjectToggleBuilder.BuildPuppetPreviewClip(toggle, avatar, pad);
            if (clip == null)
                return false;
            PuppetPad = pad;
            if (!StartAnim(avatar, toggle.Id, PreviewMode.Puppet, clip))
                return false;
            if (Changed != null)
                Changed();
            return true;
        }

        // Moves the running Puppet preview to another pad place at once. Does not redraw the window (ValueChanged only).
        public static void SetPuppet(GameObject avatar, ToggleConfiguration toggle, Vector2 pad)
        {
            if (ActiveMode != PreviewMode.Puppet || ActiveId != toggle.Id)
                return;
            AnimationClip clip = GameObjectToggleBuilder.BuildPuppetPreviewClip(toggle, avatar, pad);
            if (clip == null)
            {
                Stop();
                return;
            }
            StopBool();
            PuppetPad = pad;
            if (StartAnim(avatar, toggle.Id, PreviewMode.Puppet, clip) && ValueChanged != null)
                ValueChanged();
        }

        // Restarts with the current data of the card (after an edit), same pad place.
        public static void RestartPuppet(GameObject avatar, ToggleConfiguration toggle)
        {
            Vector2 keep = PuppetPad;
            if (!StartPuppet(avatar, toggle, keep) && Changed != null)
                Changed();
        }

        // Null when the preset can be previewed, otherwise the reason. note is null or a text about skipped parts.
        public static string CannotPreviewPreset(ToggleTweakProjectData project, PresetConfiguration preset, GameObject avatar, out string note)
        {
            note = null;
            string basic = CannotPreviewAnimBase(avatar);
            if (basic != null)
                return basic;
            var items = new List<GameObjectToggleBuilder.PreviewItem>();
            var notes = new List<string>();
            string reason = GameObjectToggleBuilder.CollectPresetItems(project, preset, avatar, items, notes);
            if (reason == null && notes.Count > 0)
                note = string.Join("; ", notes.Distinct().ToArray());
            return reason;
        }

        // Shows the result of pressing the preset (all rows in ONE clip). A running preview is reset first.
        public static bool StartPreset(GameObject avatar, ToggleTweakProjectData project, PresetConfiguration preset)
        {
            Stop();
            if (CannotPreviewPreset(project, preset, avatar, out string note) != null)
                return false;
            AnimationClip clip = GameObjectToggleBuilder.BuildPresetPreviewClip(project, preset, avatar);
            if (clip == null)
                return false;
            if (!StartAnim(avatar, preset.Id, PreviewMode.Preset, clip))
                return false;
            if (Changed != null)
                Changed();
            return true;
        }

        public static void RestartPreset(GameObject avatar, ToggleTweakProjectData project, PresetConfiguration preset)
        {
            if (!StartPreset(avatar, project, preset) && Changed != null)
                Changed();
        }

        // ---------------------------------------------------------------- start, change, stop

        // Starts the preview of this toggle at slider position s. A running preview (also of another toggle) is reset first.
        public static bool Start(GameObject avatar, ToggleConfiguration toggle, float s)
        {
            Stop();
            if (CannotPreview(toggle, avatar) != null)
                return false;
            Hook();

            var weightKeys = new HashSet<string>();
            var blockKeys = new HashSet<string>();
            foreach (ToggleAction action in toggle.actions)
            {
                if (action == null)
                    continue;
                if (action.actionType == ToggleActionType.BlendShape)
                {
                    SkinnedMeshRenderer renderer = GameObjectToggleBuilder.GetRenderer(avatar, action.targetPath);
                    int index = renderer.sharedMesh.GetBlendShapeIndex(action.blendShapeName);
                    if (weightKeys.Add(renderer.GetInstanceID() + ":" + index))
                        savedWeights.Add(new SavedWeight { renderer = renderer, index = index, weight = renderer.GetBlendShapeWeight(index) });
                    blends.Add(new BlendEntry { renderer = renderer, index = index, offValue = action.offValue, onValue = action.onValue });
                }
                else if (action.actionType == ToggleActionType.MaterialProperty)
                {
                    Renderer renderer = GameObjectToggleBuilder.GetMaterialRenderer(avatar, action.targetPath);
                    string property = MaterialPropertyName.Base(action.materialProperty);
                    if (string.IsNullOrEmpty(property))
                        continue;
                    List<Material> affected = ShaderAdapters.AffectedMaterials(renderer, action.materialProperty);
                    Material[] slots = renderer.sharedMaterials;
                    for (int i = 0; i < slots.Length; i++)
                    {
                        if (slots[i] == null || !affected.Contains(slots[i]))
                            continue;
                        if (blockKeys.Add(renderer.GetInstanceID() + ":" + i))
                        {
                            var original = new MaterialPropertyBlock();
                            renderer.GetPropertyBlock(original, i);
                            savedBlocks.Add(new SavedBlock { renderer = renderer, slot = i, block = original.isEmpty ? null : original });
                        }
                        materials.Add(new MaterialEntry
                        {
                            renderer = renderer, slot = i, property = action.materialProperty, isColor = action.isColor,
                            offValue = action.offValue, onValue = action.onValue, offColor = action.offColor, onColor = action.onColor
                        });
                    }
                }
            }

            if (blends.Count == 0 && materials.Count == 0)
            {
                Stop();
                return false;
            }

            ActiveId = toggle.Id;
            ActiveMode = PreviewMode.Radial;
            Value = Mathf.Clamp01(s);
            Apply();
            if (Changed != null)
                Changed();
            return true;
        }

        // Moves the slider position. Does not redraw the window.
        public static void SetValue(float s)
        {
            if (ActiveId == null)
                return;
            Value = Mathf.Clamp01(s);
            Apply();
            if (ValueChanged != null)
                ValueChanged();
        }

        // Restarts with the current data of the toggle (after an edit), same slider position.
        public static void Restart(GameObject avatar, ToggleConfiguration toggle)
        {
            float keep = Value;
            if (!Start(avatar, toggle, keep) && Changed != null)
                Changed();
        }

        public static void StopIfNotFor(string id)
        {
            if (ActiveId != null && ActiveId != id)
                Stop();
        }

        // Puts back the original blend shape weights and material blocks. Safe to call at any time.
        public static void Stop()
        {
            bool wasActive = ActiveId != null || savedWeights.Count > 0 || savedBlocks.Count > 0;
            StopBool();
            foreach (SavedWeight saved in savedWeights)
                if (saved.renderer != null)
                    saved.renderer.SetBlendShapeWeight(saved.index, saved.weight);
            foreach (SavedBlock saved in savedBlocks)
                if (saved.renderer != null)
                    saved.renderer.SetPropertyBlock(saved.block, saved.slot);

            savedWeights.Clear();
            savedBlocks.Clear();
            blends.Clear();
            materials.Clear();
            ActiveId = null;
            ActiveMode = PreviewMode.None;
            if (wasActive)
            {
                SceneView.RepaintAll();
                if (Changed != null)
                    Changed();
            }
        }

        private static void Apply()
        {
            float s = Value;
            foreach (BlendEntry entry in blends)
                if (entry.renderer != null)
                    entry.renderer.SetBlendShapeWeight(entry.index, Mathf.Lerp(entry.offValue, entry.onValue, s));

            var block = new MaterialPropertyBlock();
            foreach (SavedBlock slot in savedBlocks)
            {
                if (slot.renderer == null)
                    continue;
                // Start from the block the slot had, then set every previewed property of this slot.
                slot.renderer.GetPropertyBlock(block, slot.slot);
                Material[] sharedMaterials = slot.renderer.sharedMaterials;
                foreach (MaterialEntry entry in materials)
                {
                    if (entry.renderer != slot.renderer || entry.slot != slot.slot || slot.slot >= sharedMaterials.Length)
                        continue;
                    if (entry.isColor)
                        block.SetColor(MaterialPropertyName.Base(entry.property), Color.Lerp(entry.offColor, entry.onColor, s));
                    else
                        MaterialPropertyName.SetInBlock(block, sharedMaterials[slot.slot], entry.property, Mathf.Lerp(entry.offValue, entry.onValue, s));
                }
                slot.renderer.SetPropertyBlock(block, slot.slot);
            }
            SceneView.RepaintAll();
        }

        // ---------------------------------------------------------------- automatic reset

        private static void Hook()
        {
            if (hooked)
                return;
            hooked = true;
            EditorApplication.playModeStateChanged += state => Stop();
            AssemblyReloadEvents.beforeAssemblyReload += Stop;
            EditorApplication.quitting += Stop;
            // The scene must not be saved with preview values in it.
            EditorSceneManager.sceneSaving += (scene, path) => Stop();
            EditorSceneManager.sceneClosing += (scene, removing) => Stop();
            EditorSceneManager.sceneOpening += (path, mode) => Stop();
        }
    }
}

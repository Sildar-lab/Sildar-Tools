using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using VRC.SDK3.Avatars.ScriptableObjects;

namespace Sildar.ToggleTweak.Editor
{
    // Puppet cards (tt-axis-puppets): one card (ToggleKind.Puppet) = a TwoAxis or FourAxis Puppet control with 2 or 4 Float
    // parameters. The five positions reuse the Choice data: choiceOptions holds value 0 Center, 1 Up, 2 Right, 3 Down, 4 Left
    // (name + icon of 1-4 = the control's labels, clip = the clip of that position), and rows use optionValues.
    //   TwoAxis: the FX tree is a FreeformDirectional2D on (X, Y) with the five clips (PuppetChildren).
    internal static partial class GameObjectToggleBuilder
    {
        // The positions in option value order: Center, Up, Right, Down, Left. The 2D place of each in a TwoAxis tree.
        private static readonly string[] PuppetPositionNames = { "Center", "Up", "Right", "Down", "Left" };
        private static readonly Vector2[] PuppetPositions =
        {
            new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(1f, 0f), new Vector2(0f, -1f), new Vector2(-1f, 0f)
        };

        public static bool IsPuppet(ToggleConfiguration toggle)
        {
            return toggle != null && toggle.kind == ToggleKind.Puppet;
        }

        // True when the card keeps its rows per option value: a Choice card or a puppet card.
        public static bool UsesOptions(ToggleConfiguration toggle)
        {
            return toggle != null && (toggle.kind == ToggleKind.Choice || toggle.kind == ToggleKind.Puppet);
        }

        // The label of a position for lists and buttons: Center, or the typed label (Up, Right, Down, Left when none).
        public static string PuppetPositionLabel(ChoiceOption option)
        {
            if (option == null)
                return "";
            if (option.value == 0)
                return PuppetPositionNames[0];
            if (!string.IsNullOrEmpty(option.optionName))
                return option.optionName;
            return PuppetPositionNames[Mathf.Clamp(option.value, 0, 4)];
        }

        // 4 for a FourAxis card, else 2.
        public static int PuppetAxisCount(ToggleConfiguration toggle)
        {
            return toggle != null && toggle.puppetAxes == 4 ? 4 : 2;
        }

        // The names typed so far, one slot per axis ("" = not typed). A card without a list uses its parameterName as the first.
        // Axes beyond the card's own count are ignored.
        public static string[] PuppetTypedNames(ToggleConfiguration toggle)
        {
            int axes = PuppetAxisCount(toggle);
            var typed = new string[axes];
            for (int i = 0; i < axes; i++)
                typed[i] = toggle != null && toggle.puppetParameters != null && i < toggle.puppetParameters.Count
                    ? (toggle.puppetParameters[i] ?? "").Trim()
                    : "";
            if (toggle != null && typed.All(n => n.Length == 0) && !string.IsNullOrWhiteSpace(toggle.parameterName))
                typed[0] = toggle.parameterName.Trim();
            return typed;
        }

        // The parameter names of a puppet card in control order (TwoAxis: X, Y; FourAxis: Up, Right, Down, Left), the typed
        // ones only (a card after Apply has all of them). Every place that owns, lists or removes the parameters of a card goes
        // through this.
        public static List<string> PuppetParameterNames(ToggleConfiguration toggle)
        {
            return toggle == null ? new List<string>() : PuppetTypedNames(toggle).Where(n => n.Length != 0).ToList();
        }

        // The parameter names a card owns: the puppet list for a puppet card, else its one parameterName (when set).
        public static List<string> OwnedParameterNames(ToggleConfiguration toggle)
        {
            if (IsSwitchless(toggle))
                return new List<string>();
            if (IsPuppet(toggle))
                return PuppetParameterNames(toggle);
            var names = new List<string>();
            if (toggle != null && !string.IsNullOrWhiteSpace(toggle.parameterName))
                names.Add(toggle.parameterName.Trim());
            return names;
        }

        // Keeps the five fixed positions (values 0-4 in order) of a puppet card. Other options are dropped; a clip, name and
        // icon already there are kept. Clears the Choice-only flags. Returns true if anything changed.
        public static bool EnsurePuppetPositions(ToggleConfiguration toggle)
        {
            if (toggle == null)
                return false;

            bool changed = false;
            var options = new List<ChoiceOption>();
            for (int value = 0; value < 5; value++)
            {
                ChoiceOption existing = toggle.FindChoiceOption(value);
                if (existing == null)
                {
                    existing = new ChoiceOption { value = value, optionName = value == 0 ? PuppetPositionNames[0] : "" };
                    changed = true;
                }
                options.Add(existing);
            }

            if (toggle.choiceOptions == null || toggle.choiceOptions.Count != 5 || !toggle.choiceOptions.SequenceEqual(options))
            {
                toggle.choiceOptions = options;
                changed = true;
            }

            if (toggle.choiceZeroKeeps || toggle.choiceZeroButton)
            {
                toggle.choiceZeroKeeps = false;
                toggle.choiceZeroButton = false;
                changed = true;
            }

            if (toggle.puppetAxes != 2 && toggle.puppetAxes != 4)
            {
                toggle.puppetAxes = 2;
                changed = true;
            }
            if (toggle.puppetParameters == null)
            {
                toggle.puppetParameters = new List<string>();
                changed = true;
            }
            return changed;
        }

        // The children of a TwoAxis card's FreeformDirectional2D tree: Center (0,0), Up (0,1), Right (1,0), Down (0,-1),
        // Left (-1,0), each with the clip of that position.
        internal static ChildMotion[] PuppetChildren(ToggleConfiguration toggle)
        {
            var children = new ChildMotion[5];
            for (int value = 0; value < 5; value++)
            {
                ChoiceOption option = toggle.FindChoiceOption(value);
                children[value] = new ChildMotion
                {
                    motion = option != null ? option.clip : null,
                    position = PuppetPositions[value],
                    timeScale = 1f
                };
            }
            return children;
        }

        // ------------------------------------------------------------ Apply (TwoAxis)

        private const string PuppetStateName = "Puppet";
        private static readonly string[] PuppetAxisSuffixes2 = { "X", "Y" };
        private static readonly string[] PuppetAxisSuffixes4 = { "Up", "Right", "Down", "Left" };

        // The parameter names Apply uses, in control order. A card that has its names keeps them; a new card (no names yet)
        // gets TT_<Name>_X / _Y (FourAxis: _Up, _Right, _Down, _Left), with a short ID added when one is taken.
        private static List<string> ResolvePuppetNames(ToggleTweakProjectData project, ToggleConfiguration toggle, Context c)
        {
            string[] typed = PuppetTypedNames(toggle);
            if (typed.All(n => n.Length != 0))
                return typed.ToList();

            // Names not typed get TT_<Name>_<axis>; a typed name is kept in its place.
            string[] suffixes = PuppetAxisCount(toggle) == 4 ? PuppetAxisSuffixes4 : PuppetAxisSuffixes2;
            string baseName = ParameterPrefix + Sanitize(toggle.toggleName);
            string[] bases = { baseName, baseName + "_" + Short(toggle.Id, 4), baseName + "_" + Short(toggle.Id, 8), baseName + "_" + toggle.Id };
            List<string> Fill(string candidate) =>
                suffixes.Select((sfx, i) => typed[i].Length != 0 ? typed[i] : candidate + "_" + sfx).ToList();
            foreach (string candidate in bases)
            {
                List<string> names = Fill(candidate);
                if (!names.Where((n, i) => typed[i].Length == 0).Any(n => ParameterNameInUse(project, toggle, c, n)))
                    return names;
            }
            return Fill(bases[3]);
        }

        // Errors that only show at Apply: a FourAxis card adds its directions up, so a quaternion rotation curve (a clip extra
        // that no row writes; rows write Euler values, which add up fine) can not be in its position clips.
        private static void AddPuppetApplyErrors(ToggleConfiguration toggle, List<string> errors)
        {
            if (!IsPuppet(toggle) || PuppetAxisCount(toggle) != 4)
                return;
            foreach (ChoiceOption option in CardOptions(toggle))
            {
                if (option.clip == null)
                    continue;
                if (AnimationUtility.GetCurveBindings(option.clip).Any(b => b.propertyName.StartsWith("m_LocalRotation.", System.StringComparison.Ordinal)))
                {
                    errors.Add("The clip of position '" + PuppetPositionNames[Mathf.Clamp(option.value, 0, 4)] + "' has a rotation curve (m_LocalRotation) that no row writes. " +
                               "A 4-axis puppet adds its directions up and cannot add rotations like that. Remove the curve from the clip or use 2 axes.");
                    return;
                }
            }
        }

        // Makes sure a blendable row has one value for each of the positions 0-4. A row without values gets all five (its Off
        // value; a row from a Choice card keeps its On / Off per option: choiceRow). A row that already has values keeps them and
        // gets the missing positions from its value 0 (else its first value). Rows a puppet cannot blend are left alone.
        internal static void SeedPuppetValues(ToggleAction action, bool choiceRow)
        {
            if (action == null || action.actionType == ToggleActionType.GameObject ||
                action.actionType == ToggleActionType.Component || action.actionType == ToggleActionType.MaterialSwap)
                return;
            if (!action.HasOptionValues)
            {
                action.optionValues = new List<OptionValue>();
                for (int value = 0; value < 5; value++)
                    action.optionValues.Add(OptionValueOf(action, choiceRow && action.IsOnForChoice(value), value));
                return;
            }
            OptionValue basis = action.optionValues.FirstOrDefault(o => o != null && o.value == 0) ?? action.optionValues.First(o => o != null);
            for (int value = 0; value < 5; value++)
                if (!action.optionValues.Any(o => o != null && o.value == value))
                    action.optionValues.Add(new OptionValue { value = value, number = basis.number, color = basis.color, vector = basis.vector, material = basis.material });
            action.optionValues.Sort((a, b) => a.value.CompareTo(b.value));
        }

        // The Apply-only errors of a card, for the card's note (the window shows them before Apply).
        internal static List<string> PuppetApplyErrors(ToggleConfiguration toggle)
        {
            var errors = new List<string>();
            AddPuppetApplyErrors(toggle, errors);
            return errors;
        }

        // ------------------------------------------------------------ Apply (FourAxis)

        private const int PuppetDiffCount = 5;                       // 4 difference clips + the zero clip
        private static readonly string[] PuppetDiffSuffixes = { "_D_Up", "_D_Right", "_D_Down", "_D_Left", "_Zero" };

        // The FourAxis clips: per direction (Up, Right, Down, Left) a difference clip = that position's curve value minus the
        // Center value, and one zero clip with the same curves at 0. They cover the same curves as the position clips, so no
        // child of the Direct tree misses a curve (a missing curve would blend in the default value). Rewritten on every Apply.
        private static void EnsurePuppetDiffClips(ToggleTweakProjectData project, ToggleConfiguration toggle, string folder, GameObject avatar)
        {
            if (toggle.puppetDiffClips == null)
                toggle.puppetDiffClips = new List<AnimationClip>();
            while (toggle.puppetDiffClips.Count < PuppetDiffCount)
                toggle.puppetDiffClips.Add(null);
            if (toggle.puppetDiffClips.Count > PuppetDiffCount)
                toggle.puppetDiffClips.RemoveRange(PuppetDiffCount, toggle.puppetDiffClips.Count - PuppetDiffCount);

            string clipBase = CardClipBaseName(project, toggle, folder);
            var bindings = new List<EditorCurveBinding>();
            foreach (ChoiceOption option in CardOptions(toggle))
                if (option.clip != null)
                    foreach (EditorCurveBinding b in AnimationUtility.GetCurveBindings(option.clip))
                        if (!bindings.Contains(b))
                            bindings.Add(b);

            AnimationClip center = toggle.FindChoiceOption(0)?.clip;
            // Every curve some position has is also in the Center clip (the avatar's own value when Center has none), so no
            // child of the Direct tree misses a curve and Center + difference = the direction's value.
            if (center != null)
                foreach (EditorCurveBinding b in bindings)
                    if (AnimationUtility.GetEditorCurve(center, b) == null)
                    {
                        AnimationUtility.SetEditorCurve(center, b, ConstantCurve(PuppetBaseline(null, b, avatar)));
                        EditorUtility.SetDirty(center);
                        if (!string.IsNullOrEmpty(AssetDatabase.GetAssetPath(center)))
                            AssetDatabase.SaveAssetIfDirty(center);
                    }
            for (int i = 0; i < PuppetDiffCount; i++)
            {
                AnimationClip clip = EnsureDiffClipAsset(toggle.puppetDiffClips[i], folder, clipBase + PuppetDiffSuffixes[i]);
                AnimationClip direction = i < 4 ? toggle.FindChoiceOption(i + 1)?.clip : null;
                foreach (EditorCurveBinding b in bindings)
                {
                    // A curve missing from the Center clip plays the avatar's own value there (write defaults), so that value is the
                    // baseline; a curve missing from a direction clip means "no change from Center" (difference 0).
                    float value = 0f;
                    if (i < 4)
                    {
                        float baseline = PuppetBaseline(center, b, avatar);
                        value = PuppetCurveValue(direction, b, baseline) - baseline;
                    }
                    AnimationUtility.SetEditorCurve(clip, b, ConstantCurve(value));
                }
                EditorUtility.SetDirty(clip);
                if (!string.IsNullOrEmpty(AssetDatabase.GetAssetPath(clip)))
                    AssetDatabase.SaveAssetIfDirty(clip);
                toggle.puppetDiffClips[i] = clip;
            }
        }

        private static float PuppetCurveValue(AnimationClip clip, EditorCurveBinding binding, float fallback)
        {
            AnimationCurve curve = clip != null ? AnimationUtility.GetEditorCurve(clip, binding) : null;
            return curve != null && curve.length > 0 ? curve.Evaluate(0f) : fallback;
        }

        private static float PuppetBaseline(AnimationClip center, EditorCurveBinding binding, GameObject avatar)
        {
            float own = 0f;
            if (avatar != null)
                AnimationUtility.GetFloatValue(avatar, binding, out own);
            return PuppetCurveValue(center, binding, own);
        }

        private static AnimationClip EnsureDiffClipAsset(AnimationClip clip, string folder, string name)
        {
            if (clip == null)
            {
                string assetPath = folder + "/" + name + ".anim";
                clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(assetPath);
                if (clip == null)
                {
                    clip = new AnimationClip { name = name };
                    AssetDatabase.CreateAsset(clip, assetPath);
                }
            }
            clip.ClearCurves();
            return clip;
        }

        // One state with a Direct tree: child 0 = the Center clip, children 1-4 = a Simple1D tree per direction (parameter =
        // that axis, 0 = zero clip, 1 = difference clip). Every child is driven by the constant weight parameter (1), so
        // Center + sum(axis value * difference) is what plays.
        private static void EnsureFourAxisStates(
            AnimatorController controller, AnimatorStateMachine machine, ToggleConfiguration toggle,
            List<string> names, bool writeDefaults)
        {
            AnimatorState state = FindState(machine, PuppetStateName);
            if (state == null)
            {
                if (machine.states.Length != 0)
                {
                    Debug.LogWarning("Toggle Tweak: layer '" + toggle.layerName +
                        "' has a different structure than expected. It was left unchanged.");
                    return;
                }

                state = AddStateForUndo(machine, PuppetStateName, new Vector3(300f, 0f, 0f));
                state.writeDefaultValues = writeDefaults;
            }

            EnsureDbtWeightParameter(controller);
            BlendTree root = state.motion as BlendTree;
            BlendTree staleTree = null;
            if (root != null && root.blendType != BlendTreeType.Direct)
                staleTree = root;
            if (root == null || root.blendType != BlendTreeType.Direct)
            {
                root = new BlendTree
                {
                    name = "Puppet " + toggle.toggleName,
                    blendType = BlendTreeType.Direct,
                    blendParameter = DbtWeightParameter,
                    useAutomaticThresholds = false,
                    hideFlags = HideFlags.HideInHierarchy
                };
                AssetDatabase.AddObjectToAsset(root, controller);
                Undo.RegisterCreatedObjectUndo(root, UndoName);
                SetNormalizedBlendValuesOff(root);
                SetMotion(state, root);
                // The card had 2 axes: its Freeform tree is no longer used (TT-R3).
                DestroyBlendTreeFamily(controller, staleTree);
            }
            else
                RecordNow(root);

            ChildMotion[] old = root.children;
            var children = new ChildMotion[5];
            children[0] = new ChildMotion { motion = toggle.FindChoiceOption(0)?.clip, timeScale = 1f, directBlendParameter = DbtWeightParameter };
            for (int i = 0; i < 4; i++)
            {
                BlendTree axis = old.Length == 5 ? old[i + 1].motion as BlendTree : null;
                if (axis == null || axis.blendType != BlendTreeType.Simple1D)
                {
                    axis = new BlendTree { blendType = BlendTreeType.Simple1D, useAutomaticThresholds = false, hideFlags = HideFlags.HideInHierarchy };
                    AssetDatabase.AddObjectToAsset(axis, controller);
                    Undo.RegisterCreatedObjectUndo(axis, UndoName);
                }
                else
                    RecordNow(axis);
                axis.name = "Puppet " + toggle.toggleName + " " + PuppetAxisSuffixes4[i];
                axis.blendParameter = i < names.Count ? names[i] : "";
                axis.useAutomaticThresholds = false;
                axis.children = new[]
                {
                    new ChildMotion { motion = toggle.puppetDiffClips[4], threshold = 0f, timeScale = 1f },
                    new ChildMotion { motion = toggle.puppetDiffClips[i], threshold = 1f, timeScale = 1f }
                };
                EditorUtility.SetDirty(axis);
                children[i + 1] = new ChildMotion { motion = axis, timeScale = 1f, directBlendParameter = DbtWeightParameter };
            }
            root.children = children;
            EditorUtility.SetDirty(root);

            SetDefaultState(machine, state);
            EditorUtility.SetDirty(machine);
        }

        // One state with a FreeformDirectional2D tree on (X, Y): the five position clips. The tree is a sub-asset of the
        // controller, refreshed on every Apply (like EnsureSliderStates).
        private static void EnsurePuppetStates(
            AnimatorController controller, AnimatorStateMachine machine, ToggleConfiguration toggle,
            List<string> names, bool writeDefaults)
        {
            if (PuppetAxisCount(toggle) == 4)
            {
                EnsureFourAxisStates(controller, machine, toggle, names, writeDefaults);
                return;
            }

            AnimatorState state = FindState(machine, PuppetStateName);
            if (state == null)
            {
                if (machine.states.Length != 0)
                {
                    Debug.LogWarning("Toggle Tweak: layer '" + toggle.layerName +
                        "' has a different structure than expected. It was left unchanged.");
                    return;
                }

                state = AddStateForUndo(machine, PuppetStateName, new Vector3(300f, 0f, 0f));
                state.writeDefaultValues = writeDefaults;
            }

            string x = names.Count > 0 ? names[0] : "";
            string y = names.Count > 1 ? names[1] : "";
            ChildMotion[] wanted = PuppetChildren(toggle);
            BlendTree existing = state.motion as BlendTree;
            BlendTree staleTree = null;
            if (existing != null && existing.blendType == BlendTreeType.Direct)
            {
                // The card had 4 axes: a new Freeform tree, and the Direct tree with its 4 axis trees goes (TT-R3).
                staleTree = existing;
                existing = null;
            }
            if (existing == null)
            {
                var tree = new BlendTree
                {
                    name = "Puppet " + toggle.toggleName,
                    blendType = BlendTreeType.FreeformDirectional2D,
                    blendParameter = x,
                    blendParameterY = y,
                    useAutomaticThresholds = false,
                    hideFlags = HideFlags.HideInHierarchy
                };
                AssetDatabase.AddObjectToAsset(tree, controller);
                Undo.RegisterCreatedObjectUndo(tree, "Toggle Tweak");
                RecordNow(tree);
                tree.children = wanted;
                SetMotion(state, tree);
                DestroyBlendTreeFamily(controller, staleTree);
            }
            else if (existing.blendType != BlendTreeType.FreeformDirectional2D || existing.blendParameter != x ||
                     existing.blendParameterY != y || !SamePuppetChildren(existing.children, wanted))
            {
                RecordNow(existing);
                existing.blendType = BlendTreeType.FreeformDirectional2D;
                existing.blendParameter = x;
                existing.blendParameterY = y;
                existing.children = wanted;
                EditorUtility.SetDirty(existing);
            }

            SetDefaultState(machine, state);
            EditorUtility.SetDirty(machine);
        }

        // Destroys a blend tree and the trees under it (sub-assets of this controller only), through Undo.
        private static void DestroyBlendTreeFamily(AnimatorController controller, BlendTree root)
        {
            if (root == null)
                return;
            var trees = new List<BlendTree>();
            AddTreeAndChildren(root, trees, 0);
            DeleteBlendTrees(controller, trees);
        }

        // ------------------------------------------------------------ axis switch (an applied card changes 2 <-> 4 axes)

        private class PuppetSwitch
        {
            public readonly List<string> removable = new List<string>();
        }

        // The axes the FX layer of the card has now: 2 (Freeform tree), 4 (Direct tree) or 0 (no layer or another shape),
        // with the parameters that tree reads.
        private static int AppliedPuppetAxes(AnimatorController controller, ToggleConfiguration toggle, out List<string> names, out int layerIndex)
        {
            names = new List<string>();
            layerIndex = -1;
            if (controller == null || string.IsNullOrEmpty(toggle.layerName))
                return 0;
            AnimatorControllerLayer[] layers = controller.layers;
            for (int i = 0; i < layers.Length && layerIndex < 0; i++)
                if (layers[i].name == toggle.layerName)
                    layerIndex = i;
            if (layerIndex < 0 || layers[layerIndex].stateMachine == null)
                return 0;
            AnimatorState state = FindState(layers[layerIndex].stateMachine, PuppetStateName);
            BlendTree tree = state != null ? state.motion as BlendTree : null;
            if (tree == null)
                return 0;
            if (tree.blendType == BlendTreeType.FreeformDirectional2D)
            {
                names.Add(tree.blendParameter);
                names.Add(tree.blendParameterY);
                return 2;
            }
            if (tree.blendType != BlendTreeType.Direct)
                return 0;
            foreach (ChildMotion child in tree.children)
            {
                BlendTree axis = child.motion as BlendTree;
                if (axis != null && axis.blendType == BlendTreeType.Simple1D)
                    names.Add(axis.blendParameter);
            }
            return 4;
        }

        // An applied puppet card whose axes changed: the old menu control goes, the card forgets its names (Apply makes fresh
        // ones: the old X / Y are not Up / Right), and the old parameters nothing else uses are listed for removal after the
        // new tree is built (TT-R2). Null when the axes did not change.
        private static PuppetSwitch PrepareAxisSwitch(ToggleTweakProjectData project, ToggleConfiguration toggle, Context c)
        {
            if (!IsPuppet(toggle) || !IsOnAvatar(toggle))
                return null;
            List<string> oldNames;
            int layerIndex;
            int shape = AppliedPuppetAxes(c.controller, toggle, out oldNames, out layerIndex);
            if (shape == 0 || shape == PuppetAxisCount(toggle))
                return null;

            var result = new PuppetSwitch();
            if (!toggle.parameterIsExternal)
                foreach (string name in oldNames.Where(n => !string.IsNullOrEmpty(n)).Distinct())
                    if (FindParameterUsers(c.descriptor, c.controller, name, layerIndex).Count == 0 &&
                        !project.toggles.Any(t => t != null && t != toggle && OwnedParameterNames(t).Contains(name)))
                        result.removable.Add(name);

            ControlLocation old = oldNames.Count > 0
                ? FindToggleControlLocation(project, c.menu, oldNames[0], ToggleParameterKind.Puppet)
                : null;
            if (old != null)
            {
                old.page.controls.Remove(old.control);
                EditorUtility.SetDirty(old.page);
            }

            toggle.puppetParameters = new List<string>();
            toggle.parameterName = "";
            // The old names were not made by the tool and stay on the avatar; the fresh names are the card's own.
            toggle.parameterIsExternal = false;
            return result;
        }

        // Removes the old parameters of a switched card (Animator and Expression Parameters) that the new names do not use.
        private static void FinishAxisSwitch(PuppetSwitch puppetSwitch, Context c, List<string> newNames)
        {
            if (puppetSwitch == null)
                return;
            foreach (string name in puppetSwitch.removable.Where(n => !newNames.Contains(n)))
            {
                AnimatorControllerParameter[] animParams = c.controller.parameters;
                for (int i = 0; i < animParams.Length; i++)
                    if (animParams[i].name == name)
                    {
                        c.controller.RemoveParameter(i);
                        break;
                    }
                List<VRCExpressionParameters.Parameter> list = c.parameters.parameters.ToList();
                if (list.RemoveAll(p => p != null && p.name == name) > 0)
                    c.parameters.parameters = list.ToArray();
            }
        }

        private static bool SamePuppetChildren(ChildMotion[] a, ChildMotion[] b)
        {
            if (a.Length != b.Length)
                return false;
            for (int i = 0; i < a.Length; i++)
                if (a[i].motion != b[i].motion || a[i].position != b[i].position)
                    return false;
            return true;
        }

        // ------------------------------------------------------------ checks

        // Errors of a puppet card. Nothing is changed.
        private static void AddPuppetErrors(ToggleConfiguration toggle, List<string> errors)
        {
            if (!IsPuppet(toggle))
                return;

            if (toggle.puppetAxes != 2 && toggle.puppetAxes != 4)
                errors.Add("A puppet has 2 or 4 axes, not " + toggle.puppetAxes + ".");

            List<string> names = PuppetParameterNames(toggle);
            if (names.Distinct().Count() != names.Count)
                errors.Add("Two axes of the puppet use the same parameter name.");

            if (toggle.actions == null)
                return;
            for (int i = 0; i < toggle.actions.Count; i++)
            {
                ToggleAction action = toggle.actions[i];
                if (action == null)
                    continue;
                string label = "Action " + (i + 1);
                if (action.actionType == ToggleActionType.GameObject)
                    errors.Add(label + ": a puppet can only change BlendShape, Material and Transform values (they blend). Use a toggle for GameObjects.");
                else if (action.actionType == ToggleActionType.Component)
                    errors.Add(label + ": a puppet cannot turn components on and off. Use a toggle or a Choice card.");
                else if (action.actionType == ToggleActionType.MaterialSwap)
                    errors.Add(label + ": a puppet cannot swap materials (Unity cannot blend between materials). Use a toggle or a Choice card.");
            }
        }

        // ------------------------------------------------------------ menu control

        private static bool PuppetControlMatches(VRCExpressionsMenu.Control control, string parameterName)
        {
            return (control.type == VRCExpressionsMenu.Control.ControlType.TwoAxisPuppet ||
                    control.type == VRCExpressionsMenu.Control.ControlType.FourAxisPuppet) &&
                   control.subParameters != null && control.subParameters.Length > 0 &&
                   control.subParameters[0] != null && control.subParameters[0].name == parameterName;
        }

        // The TwoAxis / FourAxis control: 2 or 4 sub-parameters (a missing name stays empty) and the four labels
        // (Up, Right, Down, Left) from the name and icon of positions 1-4.
        private static VRCExpressionsMenu.Control NewPuppetControl(ToggleConfiguration toggle, string parameterName)
        {
            int axes = PuppetAxisCount(toggle);
            List<string> names = PuppetParameterNames(toggle);
            if (names.Count == 0)
                names.Add(parameterName);

            var subParameters = new VRCExpressionsMenu.Control.Parameter[axes];
            for (int i = 0; i < axes; i++)
                subParameters[i] = new VRCExpressionsMenu.Control.Parameter { name = i < names.Count ? names[i] : "" };

            var labels = new VRCExpressionsMenu.Control.Label[4];
            for (int i = 0; i < 4; i++)
            {
                ChoiceOption option = toggle.FindChoiceOption(i + 1);
                labels[i] = new VRCExpressionsMenu.Control.Label
                {
                    name = option != null && option.optionName != null ? option.optionName : "",
                    icon = option != null ? option.icon : null
                };
            }

            return new VRCExpressionsMenu.Control
            {
                name = toggle.toggleName,
                type = axes == 4 ? VRCExpressionsMenu.Control.ControlType.FourAxisPuppet : VRCExpressionsMenu.Control.ControlType.TwoAxisPuppet,
                parameter = new VRCExpressionsMenu.Control.Parameter { name = "" },
                value = 1f,
                subParameters = subParameters,
                labels = labels
            };
        }
    }
}

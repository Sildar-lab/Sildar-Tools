using System.Collections.Generic;
using System.Linq;
using UnityEditor.Animations;
using UnityEngine;

namespace Sildar.ToggleTweak.Editor
{
    // What drives one menu parameter in the avatar's FX controller: the clips Import Menu reads the actions from.
    internal class FxDriver
    {
        // true = a child of a Direct Blend Tree in `layer`; false = the whole layer `layer`.
        public bool dbt;
        public string layer = "";
        public string parameter = "";
        // true = a layer shared with other Bool toggles (one state per Bool). Each toggle gets its own layer in Toggle Tweak.
        public bool shared;
        // Write Defaults of the creator's states (a Direct Blend Tree counts as ON). ON: a property an option does not set goes
        // back to the scene value.
        public bool writeDefaults = true;
        // Toggle and Radial: Off and On clip (Off may be null: Write Defaults puts the scene value back).
        public AnimationClip on;
        public AnimationClip off;
        // Choice (Int): one clip per value.
        public readonly SortedDictionary<int, AnimationClip> options = new SortedDictionary<int, AnimationClip>();
        // Radial: the creator's middle steps (threshold 0..1 between Off and On, clip), lowest first.
        public readonly List<KeyValuePair<float, AnimationClip>> middle = new List<KeyValuePair<float, AnimationClip>>();

        public string Key => (dbt ? "dbt|" : "layer|") + layer + "|" + parameter;
    }

    // Reads the creator's FX controller. Read only: it never changes the controller.
    // Supported (first version): a Direct Blend Tree child weighted by the parameter (a clip, or a 1D tree with two clips),
    // and a layer that only tests this parameter (If/IfNot for a Bool, Equals for an Int, a 1D tree for a Radial).
    // Layers that also test other parameters (gesture layers and the like) are never taken.
    internal static class FxImportReader
    {
        // onValue: the value a Toggle control sets (a toggle on an Int parameter, for example 1 of 'Steppies 2.0').
        public static FxDriver Find(AnimatorController fx, string parameter, ImportItemType type, out string note, float onValue = 1f)
        {
            FxDriver driver = FindOne(fx, parameter, type, out note, onValue);
            AddBaseToOff(fx, driver);
            return driver;
        }

        // Puppet (TwoAxis): a state whose motion is a FreeformDirectional2D tree on (X, Y) with one clip at each of Center (0,0),
        // Up (0,1), Right (1,0), Down (0,-1) and Left (-1,0): the 5 clips go to `options` 0-4. The tree may also be a child of a
        // Direct tree (dbt). Any other shape, an extra child, a second tree or any other use of X or Y gives no driver and a note.
        // FourAxis (4 parameters) is not read: its creator shapes differ and the clips would need summing (no driver, a note).
        public static FxDriver FindPuppet(AnimatorController fx, IList<string> parameters, out string note)
        {
            note = null;
            if (fx == null || parameters == null || parameters.Count == 0)
                return null;
            if (parameters.Count != 2)
            {
                note = "A FourAxisPuppet tree is not read yet.";
                return null;
            }
            string x = parameters[0], y = parameters[1];

            var found = new List<KeyValuePair<AnimatorControllerLayer, AnimatorState>>();
            var trees = new List<BlendTree>();
            bool nested = false, other = false;
            foreach (AnimatorControllerLayer layer in fx.layers)
            {
                if (layer == null || layer.stateMachine == null)
                    continue;
                if (MenuImportScanner.AllTransitions(layer.stateMachine).Any(t => t.conditions.Any(cn => cn.parameter == x || cn.parameter == y)))
                    other = true;
                foreach (AnimatorState state in MenuImportScanner.AllStates(layer.stateMachine))
                {
                    if (state.timeParameterActive && (state.timeParameter == x || state.timeParameter == y))
                        other = true;
                    var inState = new List<BlendTree>();
                    CollectPuppetTrees(state.motion, x, y, 0, inState);
                    if (inState.Count == 0)
                    {
                        if (MenuImportScanner.BlendUses(state.motion as BlendTree, x, 0) || MenuImportScanner.BlendUses(state.motion as BlendTree, y, 0))
                            other = true;
                        continue;
                    }
                    foreach (BlendTree t in inState)
                    {
                        found.Add(new KeyValuePair<AnimatorControllerLayer, AnimatorState>(layer, state));
                        trees.Add(t);
                    }
                    if (state.motion != inState[0])
                        nested = true;
                }
            }

            if (trees.Count == 0)
            {
                if (other)
                    note = "The FX uses '" + x + "' or '" + y + "' in a way Toggle Tweak can't read.";
                return null;
            }
            if (trees.Count > 1 || other)
            {
                note = "More than one place in the FX drives '" + x + "' / '" + y + "'.";
                return null;
            }

            BlendTree tree = trees[0];
            var driver = new FxDriver { dbt = nested, layer = found[0].Key.name, parameter = x, writeDefaults = nested || found[0].Value.writeDefaultValues };
            if (tree.children.Length != 5)
            {
                note = "The puppet tree has " + tree.children.Length + " motions; it needs exactly Center, Up, Right, Down and Left.";
                return null;
            }
            Vector2[] places = { Vector2.zero, Vector2.up, Vector2.right, Vector2.down, Vector2.left };
            foreach (ChildMotion child in tree.children)
            {
                int index = System.Array.FindIndex(places, p => (p - child.position).sqrMagnitude < 0.0001f);
                if (index < 0)
                {
                    note = "The puppet tree has a motion at (" + child.position.x + ", " + child.position.y + "), not at Center, Up, Right, Down or Left.";
                    return null;
                }
                if (!(child.motion is AnimationClip clip) || driver.options.ContainsKey(index))
                {
                    note = "The puppet tree motion at " + new[] { "Center", "Up", "Right", "Down", "Left" }[index] + " is not one clip.";
                    return null;
                }
                driver.options[index] = clip;
            }
            return driver;
        }

        private static void CollectPuppetTrees(Motion motion, string x, string y, int depth, List<BlendTree> into)
        {
            var tree = motion as BlendTree;
            if (tree == null || depth > 6)
                return;
            if (tree.blendType == BlendTreeType.FreeformDirectional2D && tree.blendParameter == x && tree.blendParameterY == y)
            {
                into.Add(tree);
                return;
            }
            if (tree.blendType == BlendTreeType.Direct)
                foreach (ChildMotion child in tree.children)
                    CollectPuppetTrees(child.motion, x, y, depth + 1, into);
        }

        private static FxDriver FindOne(AnimatorController fx, string parameter, ImportItemType type, out string note, float onValue)
        {
            FxDriver driver = FindDirect(fx, parameter, type, out note, onValue);
            // A clip that only sets other Animator parameters (smoothing, "AAP"): follow the first one, one step.
            if (driver != null && driver.on != null && OnlyAnimatorCurves(driver.on, out string next) && next != parameter)
            {
                // The inner driver keeps its own parameter (Apply removes that driver, and the outer link weighted by the menu parameter).
                FxDriver inner = FindDirect(fx, next, type, out string innerNote, 1f);
                if (inner != null)
                    return inner;
                note = innerNote ?? "The FX driver only sets the Animator parameter '" + next + "'; nothing drives that.";
                return null;
            }
            return driver;
        }

        // A curve the On clip sets but the Off clip does not: in game it shows what an always-on layer ABOVE the driver's layer
        // sets (a creator avatar: 'Ear Accessory ABC initial' hides A, B and C; the toggles' idle state is an empty clip). Without this
        // the Off value is the scene value, and a toggle whose On look is already in the scene reads as 0 rows.
        // Off becomes a new clip in memory (the creator's Off curves + those values); the importer copies it into the project.
        internal static void AddBaseToOff(AnimatorController fx, FxDriver driver)
        {
            if (fx == null || driver == null || driver.on == null)
                return;
            int driverIndex = System.Array.FindIndex(fx.layers, l => l != null && l.name == driver.layer);
            if (driverIndex <= 0)
                return;
            Dictionary<UnityEditor.EditorCurveBinding, float> baseValues = BaseValues(fx, driverIndex);
            if (baseValues.Count == 0)
                return;

            var missing = new List<KeyValuePair<UnityEditor.EditorCurveBinding, float>>();
            foreach (UnityEditor.EditorCurveBinding b in UnityEditor.AnimationUtility.GetCurveBindings(driver.on))
                if (baseValues.TryGetValue(b, out float value) &&
                    (driver.off == null || UnityEditor.AnimationUtility.GetEditorCurve(driver.off, b) == null))
                    missing.Add(new KeyValuePair<UnityEditor.EditorCurveBinding, float>(b, value));
            if (missing.Count == 0)
                return;

            AnimationClip off = driver.off != null ? Object.Instantiate(driver.off) : new AnimationClip();
            off.name = driver.off != null ? driver.off.name : driver.on.name + " Off";
            foreach (KeyValuePair<UnityEditor.EditorCurveBinding, float> m in missing)
                UnityEditor.AnimationUtility.SetEditorCurve(off, m.Key, AnimationCurve.Constant(0f, 0f, m.Value));
            driver.off = off;
        }

        // Values set by the always-on layers above `belowIndex`: a layer with no transitions whose default state plays a constant
        // clip. A later layer wins, as in game.
        private static Dictionary<UnityEditor.EditorCurveBinding, float> BaseValues(AnimatorController fx, int belowIndex)
        {
            var values = new Dictionary<UnityEditor.EditorCurveBinding, float>();
            for (int i = 0; i < belowIndex; i++)
            {
                AnimatorControllerLayer layer = fx.layers[i];
                if (layer == null || layer.stateMachine == null || (i > 0 && layer.defaultWeight <= 0f))
                    continue;
                if (MenuImportScanner.AllTransitions(layer.stateMachine).Any())
                    continue;
                if (!(layer.stateMachine.defaultState?.motion is AnimationClip clip))
                    continue;
                foreach (UnityEditor.EditorCurveBinding b in UnityEditor.AnimationUtility.GetCurveBindings(clip))
                {
                    AnimationCurve curve = UnityEditor.AnimationUtility.GetEditorCurve(clip, b);
                    if (curve == null || curve.length == 0 || curve.keys.Any(k => !Mathf.Approximately(k.value, curve.keys[0].value)))
                        continue;
                    values[b] = curve.keys[0].value;
                }
            }
            return values;
        }

        // True when every curve of the clip is an Animator parameter; `first` = the first such parameter.
        private static bool OnlyAnimatorCurves(AnimationClip clip, out string first)
        {
            first = null;
            UnityEditor.EditorCurveBinding[] bindings = UnityEditor.AnimationUtility.GetCurveBindings(clip);
            if (bindings.Length == 0 || bindings.Any(b => b.type != typeof(Animator)))
                return false;
            first = bindings[0].propertyName;
            return true;
        }

        private static FxDriver FindDirect(AnimatorController fx, string parameter, ImportItemType type, out string note, float onValue)
        {
            note = null;
            if (fx == null || string.IsNullOrEmpty(parameter))
                return null;

            foreach (AnimatorControllerLayer layer in fx.layers)
            {
                if (layer == null || layer.stateMachine == null)
                    continue;

                // 1. A Direct Blend Tree child weighted by the parameter.
                foreach (AnimatorState state in MenuImportScanner.AllStates(layer.stateMachine))
                {
                    var tree = state.motion as BlendTree;
                    if (tree == null || tree.blendType != BlendTreeType.Direct)
                        continue;
                    Motion child = FindDirectChild(tree, parameter, 0);
                    if (child == null)
                        continue;
                    var driver = new FxDriver { dbt = true, layer = layer.name, parameter = parameter };
                    if (child is AnimationClip clip)
                    {
                        driver.on = clip;
                        return driver;
                    }
                    bool read = type == ImportItemType.ChoiceCard
                        ? ReadChoiceTree(child as BlendTree, driver, out note)
                        : ReadOneD(child as BlendTree, driver, out note);
                    return read ? driver : null;
                }

                // 2. A layer that only tests this parameter.
                FxDriver fromLayer = ReadLayer(layer, parameter, type, ref note, onValue);
                if (fromLayer != null)
                    return fromLayer;
            }
            return null;
        }

        // The motion of the Direct Blend Tree child weighted by `parameter` (nested Direct trees too).
        private static Motion FindDirectChild(BlendTree tree, string parameter, int depth)
        {
            if (tree == null || depth > 6)
                return null;
            foreach (ChildMotion child in tree.children)
            {
                if (child.directBlendParameter == parameter && child.motion != null)
                    return child.motion;
                var inner = child.motion as BlendTree;
                // The common layout: a child with a constant weight whose motion is a 1D tree on the parameter.
                if (inner != null && inner.blendType == BlendTreeType.Simple1D && inner.blendParameter == parameter)
                    return inner;
                if (inner != null && inner.blendType == BlendTreeType.Direct)
                {
                    Motion found = FindDirectChild(inner, parameter, depth + 1);
                    if (found != null)
                        return found;
                }
            }
            return null;
        }

        // A 1D tree with two clips: the lowest threshold is Off, the highest On.
        private static bool ReadOneD(BlendTree tree, FxDriver driver, out string note)
        {
            note = null;
            if (tree == null || tree.blendType != BlendTreeType.Simple1D)
            {
                note = "The FX driver is not a clip or a simple 1D blend tree.";
                return false;
            }
            ChildMotion[] children = tree.children.OrderBy(c => c.threshold).ToArray();
            if (children.Length < 2 || children.Any(c => !(c.motion is AnimationClip)))
            {
                note = "The blend tree has " + children.Length + " motions that are not all clips; only clips are read.";
                return false;
            }
            driver.off = (AnimationClip)children[0].motion;
            driver.on = (AnimationClip)children[children.Length - 1].motion;
            // A radial with middle steps (Boob Size 1/2/3): kept as they are, at their place between Off (0) and On (1).
            float low = children[0].threshold, high = children[children.Length - 1].threshold;
            for (int i = 1; i < children.Length - 1; i++)
                driver.middle.Add(new KeyValuePair<float, AnimationClip>(Mathf.InverseLerp(low, high, children[i].threshold), (AnimationClip)children[i].motion));
            return true;
        }

        // A state played by Motion Time (Horn Hue): the clip at its start is Off, at its end On. New clips in memory;
        // the importer copies them into the project.
        private static bool ReadMotionTime(AnimatorState state, FxDriver driver, out string note)
        {
            note = null;
            // A 1D tree whose motions are all the same clip plays just that clip (Snezha: Hair/hue, Style/hue).
            AnimationClip clip = MotionTimePoints.ClipOf(state);
            if (clip == null)
            {
                note = "The Motion Time state '" + state.name + "' has no clip.";
                return false;
            }
            // A clip with several looks (Breast 3, Ear_Type 5): each key position is a point; the first is Off, the last On, the
            // others middle steps placed between them (the last look is moved to the end of the slider).
            List<float> points = MotionTimePoints.Of(clip);
            if (MotionTimePoints.IsPointList(points))
            {
                float first = points[0], last = points[points.Count - 1];
                driver.off = Sample(clip, first, clip.name + " Point 1");
                driver.on = Sample(clip, last, clip.name + " Point " + points.Count);
                for (int i = 1; i < points.Count - 1; i++)
                    driver.middle.Add(new KeyValuePair<float, AnimationClip>((points[i] - first) / (last - first),
                        Sample(clip, points[i], clip.name + " Point " + (i + 1))));
                return true;
            }
            driver.off = Sample(clip, 0f, clip.name + " Start");
            driver.on = Sample(clip, clip.length, clip.name + " End");
            return true;
        }

        private static AnimationClip Sample(AnimationClip source, float time, string name)
        {
            var result = new AnimationClip { name = name };
            foreach (UnityEditor.EditorCurveBinding binding in UnityEditor.AnimationUtility.GetCurveBindings(source))
            {
                AnimationCurve curve = UnityEditor.AnimationUtility.GetEditorCurve(source, binding);
                if (curve != null)
                    UnityEditor.AnimationUtility.SetEditorCurve(result, binding, AnimationCurve.Constant(0f, 0f, curve.Evaluate(time)));
            }
            foreach (UnityEditor.EditorCurveBinding binding in UnityEditor.AnimationUtility.GetObjectReferenceCurveBindings(source))
            {
                UnityEditor.ObjectReferenceKeyframe[] keys = UnityEditor.AnimationUtility.GetObjectReferenceCurve(source, binding);
                if (keys == null || keys.Length == 0)
                    continue;
                UnityEditor.ObjectReferenceKeyframe pick = keys[0];
                foreach (UnityEditor.ObjectReferenceKeyframe k in keys)
                    if (k.time <= time + 0.0001f)
                        pick = k;
                UnityEditor.AnimationUtility.SetObjectReferenceCurve(result, binding,
                    new[] { new UnityEditor.ObjectReferenceKeyframe { time = 0f, value = pick.value } });
            }
            return result;
        }

        // Choice (Int) in a 1D tree: each threshold is one value, its clip that option's clip.
        private static bool ReadChoiceTree(BlendTree tree, FxDriver driver, out string note)
        {
            note = null;
            if (tree == null || tree.blendType != BlendTreeType.Simple1D || tree.children.Any(c => !(c.motion is AnimationClip)))
            {
                note = "The FX driver of this Choice is not a 1D blend tree of clips.";
                return false;
            }
            foreach (ChildMotion child in tree.children)
                driver.options[Mathf.RoundToInt(child.threshold)] = (AnimationClip)child.motion;
            return driver.options.Count > 0;
        }

        private static FxDriver ReadLayer(AnimatorControllerLayer layer, string parameter, ImportItemType type, ref string note, float onValue)
        {
            var conditions = new List<AnimatorCondition>();
            var destinations = new List<KeyValuePair<AnimatorCondition, AnimatorState>>();
            foreach (AnimatorTransitionBase t in MenuImportScanner.AllTransitions(layer.stateMachine))
            {
                foreach (AnimatorCondition condition in t.conditions)
                {
                    conditions.Add(condition);
                    if (condition.parameter == parameter && t.destinationState != null)
                        destinations.Add(new KeyValuePair<AnimatorCondition, AnimatorState>(condition, t.destinationState));
                }
            }

            AnimatorState timeState = MenuImportScanner.AllStates(layer.stateMachine)
                .FirstOrDefault(s => s.timeParameterActive && s.timeParameter == parameter);
            bool usesParameter = conditions.Any(c => c.parameter == parameter) || timeState != null ||
                                 MenuImportScanner.AllStates(layer.stateMachine).Any(s => s.motion is BlendTree bt && bt.blendParameter == parameter);
            if (!usesParameter)
                return null;
            // A layer that also tests other parameters: only a Bool toggle in a layer of Bool toggles is read (one idle state and
            // one state per Bool, Snezha: Style/top). Gesture layers and transitions that mix parameters are never taken.
            if (conditions.Any(c => c.parameter != parameter))
                return ReadSharedBoolLayer(layer, parameter, type, ref note);

            var driver = new FxDriver { dbt = false, layer = layer.name, parameter = parameter };
            // A radial played by Motion Time (one state, the parameter scrubs its clip).
            if (timeState != null && type != ImportItemType.ChoiceCard)
                return ReadMotionTime(timeState, driver, out note) ? driver : null;
            if (type == ImportItemType.Slider)
            {
                AnimatorState state = MenuImportScanner.AllStates(layer.stateMachine)
                    .FirstOrDefault(s => s.motion is BlendTree bt && bt.blendParameter == parameter);
                return state != null && ReadOneD(state.motion as BlendTree, driver, out note) ? driver : null;
            }

            if (type == ImportItemType.ChoiceCard)
            {
                foreach (KeyValuePair<AnimatorCondition, AnimatorState> d in destinations)
                    if (d.Key.mode == AnimatorConditionMode.Equals && d.Value.motion is AnimationClip clip)
                        driver.options[Mathf.RoundToInt(d.Key.threshold)] = clip;
                driver.writeDefaults = destinations.All(d => d.Value.writeDefaultValues);
                if (driver.options.Count == 0)
                {
                    note = "The FX layer '" + layer.name + "' has no 'Equals' states with clips.";
                    return null;
                }
                return driver;
            }

            // Bool toggle: If -> On, IfNot -> Off (a Float used like a Bool: Greater -> On, Less -> Off).
            foreach (KeyValuePair<AnimatorCondition, AnimatorState> d in destinations)
            {
                var clip = d.Value.motion as AnimationClip;
                if (d.Key.mode == AnimatorConditionMode.If || d.Key.mode == AnimatorConditionMode.Greater)
                    driver.on = clip;
                else if (d.Key.mode == AnimatorConditionMode.IfNot || d.Key.mode == AnimatorConditionMode.Less)
                    driver.off = clip;
                // A toggle on an Int parameter (Pawprint Steps! sets 'Steppies 2.0' to 1): Equals its value -> On, NotEqual -> Off.
                else if (d.Key.mode == AnimatorConditionMode.Equals && Mathf.Approximately(d.Key.threshold, onValue))
                    driver.on = clip;
                else if (d.Key.mode == AnimatorConditionMode.NotEqual && Mathf.Approximately(d.Key.threshold, onValue))
                    driver.off = clip;
            }
            if (driver.on == null)
            {
                note = "The FX layer '" + layer.name + "' has no On state with a clip.";
                return null;
            }
            return driver;
        }

        // A Bool toggle in a layer shared with other Bools: every transition that tests the parameter tests only it, and every
        // 'If' leads to the same state with a clip (On). Off is the layer's default state (its clip, or none: Write Defaults).
        private static FxDriver ReadSharedBoolLayer(AnimatorControllerLayer layer, string parameter, ImportItemType type, ref string note)
        {
            note = "The FX layer '" + layer.name + "' also uses other parameters; it is not read.";
            if (type != ImportItemType.Toggle)
                return null;

            var onStates = new HashSet<AnimatorState>();
            foreach (AnimatorTransitionBase t in MenuImportScanner.AllTransitions(layer.stateMachine))
            {
                if (!t.conditions.Any(c => c.parameter == parameter))
                    continue;
                if (t.conditions.Any(c => c.parameter != parameter))
                    return null;
                if (t.conditions.Any(c => c.mode == AnimatorConditionMode.If) && t.destinationState != null)
                    onStates.Add(t.destinationState);
            }
            if (onStates.Count != 1)
                return null;
            AnimatorState on = onStates.First();
            AnimatorState idle = layer.stateMachine.defaultState;
            if (!(on.motion is AnimationClip onClip) || idle == null || idle == on || (idle.motion != null && !(idle.motion is AnimationClip)))
                return null;

            note = null;
            return new FxDriver
            {
                dbt = false, layer = layer.name, parameter = parameter, shared = true,
                on = onClip, off = idle.motion as AnimationClip
            };
        }
    }
}
